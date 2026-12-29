using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Alias.Crm.IntegrationTests.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// The real CRM host behind a real Kestrel listener on a dynamic loopback port, and raw HTTP/1.1 requests to it, for what the
/// in-memory <c>TestServer</c> cannot show: it drops request headers with an empty value, and it has no socket to close. The
/// scheme is set to https before the host's pipeline, as behind a TLS-terminating proxy, because the session and antiforgery
/// cookies are Secure. Sessions come from a <see cref="CrmHost"/> on the same database (shared Data Protection keys).
/// </summary>
internal sealed class LoopbackKestrel : IAsyncDisposable
{
    private readonly CrmHost _host;

    private LoopbackKestrel(CrmHost host, int port)
    {
        _host = host;
        Port = port;
    }

    public int Port { get; }

    public static LoopbackKestrel Start(string app)
    {
        var host = new CrmHost(app, services => services.AddSingleton<IStartupFilter, HttpsScheme>());
        host.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        host.StartServer();
        var addresses = host.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses;
        return new LoopbackKestrel(host, new Uri(Assert.Single(addresses)).Port);
    }

    /// <summary>
    /// The exact bytes of a create with the session's cookies and antiforgery token; <paramref name="headerLines"/> are added
    /// as written, so <c>"Idempotency-Key:"</c> is a header with an empty value.
    /// </summary>
    public byte[] CreateRequest(ApiSession session, string json, params string[] headerLines)
    {
        ArgumentNullException.ThrowIfNull(session);
        var body = Encoding.UTF8.GetBytes(json);
        var lines = new List<string>
        {
            "POST " + AccountsContract.Accounts + " HTTP/1.1",
            "Host: localhost:" + Port.ToString(CultureInfo.InvariantCulture),
            "Connection: close",
            "Content-Type: application/json",
            "Content-Length: " + body.Length.ToString(CultureInfo.InvariantCulture),
            "Cookie: " + string.Join("; ", session.Client.Cookies.Select(c => c.Key + "=" + c.Value)),
            AuthContract.CompanyHeader + ": " + session.Company.ToString("D"),
            AuthContract.AntiforgeryHeader + ": " + session.Client.AntiforgeryToken
        };
        lines.AddRange(headerLines);
        return Encoding.ASCII.GetBytes(string.Join("\r\n", lines) + "\r\n\r\n").Concat(body).ToArray();
    }

    /// <summary>Opens a connection and writes <paramref name="request"/>; the caller reads the answer or drops the connection.</summary>
    public async Task<TcpClient> SendAsync(byte[] request)
    {
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, Port, TestContext.Current.CancellationToken);
        await client.GetStream().WriteAsync(request, TestContext.Current.CancellationToken);
        return client;
    }

    public async Task<HttpResponseMessage> ExchangeAsync(byte[] request)
    {
        using var client = await SendAsync(request);
        using var received = new MemoryStream();
        await client.GetStream().CopyToAsync(received, TestContext.Current.CancellationToken);
        return Parse(received.ToArray());
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    /// <summary>Status, headers and (possibly chunked) body. Latin-1 keeps one character per byte while splitting.</summary>
    private static HttpResponseMessage Parse(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        Assert.True(end > 0, "no complete HTTP response: " + text);
        var head = text[..end].Split("\r\n");
        var headers = head.Skip(1).Select(line => line.Split(':', 2)).ToList();
        var body = text[(end + 4)..];
        if (headers.Any(h => h[0].Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)))
        {
            body = Dechunk(body);
        }

        var status = int.Parse(head[0].Split(' ')[1], CultureInfo.InvariantCulture);
        var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(Encoding.Latin1.GetBytes(body)) };
        foreach (var header in headers)
        {
            if (header[0].Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(header[1].Trim());
            }
            else
            {
                response.Headers.TryAddWithoutValidation(header[0], header[1].Trim());
            }
        }

        return response;
    }

    private static string Dechunk(string body)
    {
        var result = new StringBuilder();
        var position = 0;
        while (true)
        {
            var lineEnd = body.IndexOf("\r\n", position, StringComparison.Ordinal);
            Assert.True(lineEnd >= 0, "truncated chunked body");
            var size = int.Parse(body[position..lineEnd], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (size == 0)
            {
                return result.ToString();
            }

            result.Append(body, lineEnd + 2, size);
            position = lineEnd + 2 + size + 2;
        }
    }

    private sealed class HttpsScheme : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(static (context, following) =>
            {
                context.Request.Scheme = "https";
                return following(context);
            });
            next(app);
        };
    }
}
