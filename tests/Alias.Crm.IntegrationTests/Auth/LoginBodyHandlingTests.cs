using System.Net;
using System.Text;
using System.Text.Json;
using Alias.Core.AspNetCore.Endpoints;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Identity;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// Review round 2 (T03-1 / L1): login body read errors are answered with a pinned problem and never set a cookie — an
/// unknown charset on a JSON media type is 415 <c>unsupported-media-type</c>; a body over 8 KB is 400
/// <c>validation-failed</c>, also when it is sent chunked without a Content-Length (review round 3, L-2); a body that
/// cannot be read to the end is 400; only no charset or UTF-8 is accepted (RFC 8259; review round 3, L-1).
/// </summary>
public sealed class LoginBodyHandlingTests
{
    private readonly PostgresFixture _db;

    public LoginBodyHandlingTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-01 login with application/json and an unknown charset is rejected with 415 and sets no cookie")]
    public async Task UnknownCharsetIsUnsupportedMediaType()
    {
        var (host, user) = await HostWithUserAsync();
        await using (host)
        {
            using var http = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
            using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password })));
            content.Headers.TryAddWithoutValidation("Content-Type", "application/json; charset=bogus");

            using var response = await http.PostAsync(new Uri(AuthContract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

            Assert.Empty(ApiClient.SetCookieHeaders(response));
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.UnsupportedMediaType);
        }
    }

    [Fact(DisplayName = "AT-M1-01 login with a body over 8 KB is rejected with 400 validation-failed and sets no cookie")]
    public async Task OversizedBodyIsRejected()
    {
        var (host, user) = await HostWithUserAsync();
        await using (host)
        {
            using var http = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

            // Valid credentials, padded past the limit with an extra property the binder would otherwise ignore.
            var json = JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password, padding = new string('a', 9 * 1024) });
            using var content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await http.PostAsync(new Uri(AuthContract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

            Assert.Empty(ApiClient.SetCookieHeaders(response));
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.LoginInvalid);
        }
    }

    [Theory(DisplayName = "AT-M1-01 login with application/json and a charset other than UTF-8 is rejected with 415 and sets no cookie")]
    [InlineData("application/json; charset=utf-16")]
    [InlineData("application/json; charset=iso-8859-1")]
    [InlineData("application/json; charset=\"\"")]
    public async Task NonUtf8CharsetIsUnsupportedMediaType(string contentType)
    {
        var (host, user) = await HostWithUserAsync();
        await using (host)
        {
            using var http = NewHttp(host);
            using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password })));
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);

            using var response = await http.PostAsync(new Uri(AuthContract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

            Assert.Empty(ApiClient.SetCookieHeaders(response));
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.UnsupportedMediaType);
        }
    }

    [Theory(DisplayName = "AT-M1-01 login with application/json without a charset or with UTF-8 succeeds")]
    [InlineData("application/json")]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("application/json; charset=\"UTF-8\"")]
    [InlineData("application/problem+json; charset=UTF-8")]
    public async Task Utf8OrNoCharsetIsAccepted(string contentType)
    {
        var (host, user) = await HostWithUserAsync();
        await using (host)
        {
            using var http = NewHttp(host);
            using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password })));
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);

            using var response = await http.PostAsync(new Uri(AuthContract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.NotEmpty(ApiClient.SetCookieHeaders(response));
        }
    }

    [Fact(DisplayName = "AT-M1-01 login with a UTF-8 byte order mark before the JSON body succeeds")]
    public async Task Utf8ByteOrderMarkIsAccepted()
    {
        var (host, user) = await HostWithUserAsync();
        await using (host)
        {
            using var http = NewHttp(host);
            var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password }));
            using var content = new ByteArrayContent([0xEF, 0xBB, 0xBF, .. json]);
            content.Headers.TryAddWithoutValidation("Content-Type", "application/json");

            using var response = await http.PostAsync(new Uri(AuthContract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
    }

    [Fact(DisplayName = "AT-M1-01 login with a chunked body over 8 KB and no Content-Length is rejected with 400 validation-failed and sets no cookie")]
    public async Task OversizedBodyWithoutContentLengthIsRejected()
    {
        var seen = new RequestShapeCapture(AuthContract.Login);
        var (host, user) = await HostWithUserAsync(services => services.AddSingleton<IStartupFilter>(seen));
        await using (host)
        {
            using var http = NewHttp(host);
            var json = JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password, padding = new string('a', 9 * 1024) });

            // A non-seekable stream: the client cannot compute a length and sends the body chunked.
            using var content = new StreamContent(new NonSeekableStream(Encoding.UTF8.GetBytes(json)));
            content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(AuthContract.Login, UriKind.Relative)) { Content = content };
            request.Headers.TransferEncodingChunked = true;

            using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

            Assert.True(seen.Captured, "the login request did not reach the host");
            Assert.Null(seen.ContentLength);
            Assert.Empty(ApiClient.SetCookieHeaders(response));
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.LoginInvalid);
            Assert.DoesNotContain("required", problem.RootElement.GetProperty("title").GetString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    // T03 review round 3 follow-up R3-2 (implemented in T04): text that is not valid Unicode inside a JSON string must be a
    // validation failure, not a server error.
    [Theory(DisplayName = "AT-M1-01 R3-2 login JSON with invalid UTF-8 or an unpaired surrogate escape inside a string is rejected with 400 validation-failed and sets no cookie")]
    [InlineData("password", "invalid-utf8")]
    [InlineData("userName", "invalid-utf8")]
    [InlineData("password", "lone-surrogate")]
    [InlineData("userName", "lone-surrogate")]
    [InlineData("none", "control")]
    public async Task InvalidUnicodeInsideAStringIsRejected(string field, string kind)
    {
        var (host, user) = await HostWithUserAsync();
        await using (host)
        {
            using var http = NewHttp(host);
            var bad = kind == "invalid-utf8" ? new byte[] { 0x61, 0xC3, 0x28, 0xFF, 0x62 } : Encoding.ASCII.GetBytes("a\\ud800b");
            var userName = field == "userName" ? bad : Encoding.UTF8.GetBytes(JsonEncodedText.Encode(user.UserName).ToString());
            var password = field == "password" ? bad : Encoding.UTF8.GetBytes(JsonEncodedText.Encode(user.Password).ToString());
            var body = Encoding.UTF8.GetBytes("{\"userName\":\"")
                .Concat(userName)
                .Concat(Encoding.UTF8.GetBytes("\",\"password\":\""))
                .Concat(password)
                .Concat(Encoding.UTF8.GetBytes("\"}"))
                .ToArray();
            using var content = new ByteArrayContent(body);
            content.Headers.TryAddWithoutValidation("Content-Type", "application/json");

            using var response = await http.PostAsync(new Uri(AuthContract.Login, UriKind.Relative), content, TestContext.Current.CancellationToken);

            if (kind == "control")
            {
                // The body built the same way but without the bad bytes logs in: the 400s above are about the bad text.
                Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
                return;
            }

            Assert.Empty(ApiClient.SetCookieHeaders(response));
            using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.LoginInvalid);
        }
    }

    // T03 review round 3 follow-up N-2: the 8 KB limit is inclusive — exactly 8192 bytes (chunked) are read as a body.
    [Theory(DisplayName = "AT-M1-01 N-2 a chunked login body of exactly 8192 bytes is accepted as a body and 8193 bytes is rejected with 400 validation-failed")]
    [InlineData(8192, true)]
    [InlineData(8193, false)]
    public async Task ChunkedBodyLimitIsInclusive(int size, bool accepted)
    {
        var seen = new RequestShapeCapture(AuthContract.Login);
        var (host, user) = await HostWithUserAsync(services => services.AddSingleton<IStartupFilter>(seen));
        await using (host)
        {
            using var http = NewHttp(host);
            var unpadded = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password, padding = string.Empty }));
            var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { userName = user.UserName, password = user.Password, padding = new string('a', size - unpadded) }));
            Assert.Equal(size, json.Length);
            using var content = new StreamContent(new NonSeekableStream(json));
            content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(AuthContract.Login, UriKind.Relative)) { Content = content };
            request.Headers.TransferEncodingChunked = true;

            using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

            Assert.True(seen.Captured, "the login request did not reach the host");
            Assert.Null(seen.ContentLength);
            if (accepted)
            {
                Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
                Assert.NotEmpty(ApiClient.SetCookieHeaders(response));
            }
            else
            {
                Assert.Empty(ApiClient.SetCookieHeaders(response));
                using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.LoginInvalid);
            }
        }
    }

    // TestServer cannot deliver a body that fails while being read (a failing client stream surfaces as an exception in the
    // client, not on the server), so the read-error paths call the handler directly with a failing request body.
    [Theory(DisplayName = "AT-M1-01 login whose body read fails with an I/O error is rejected with 400 validation-failed and sets no cookie")]
    [InlineData("io")]
    [InlineData("bad-request")]
    public async Task BodyReadErrorIsRejected(string failure)
    {
        await using var host = new CrmHost(_db.App());
        using var scope = host.Services.CreateScope();
        Exception error = failure == "io"
            ? new IOException("Simulated read failure.")
            : new BadHttpRequestException("Simulated bad request body.", StatusCodes.Status400BadRequest);
        var http = HandlerContext(scope.ServiceProvider, error);

        var result = await LoginHandlerAsync(scope.ServiceProvider, http);

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(AuthContract.Problems.LoginInvalid.Status, problem.StatusCode);
        Assert.Equal(AuthContract.Problems.LoginInvalid.Type, problem.ProblemDetails.Type);
        Assert.Equal(AuthContract.Problems.LoginInvalid.MessageKey, problem.ProblemDetails.Extensions["messageKey"]);
        Assert.False(http.Response.Headers.ContainsKey(HeaderNames.SetCookie));
    }

    [Fact(DisplayName = "AT-M1-01 an unexpected failure while reading the login body is not turned into a 4xx (it reaches the exception handler)")]
    public async Task UnexpectedBodyFailurePropagates()
    {
        await using var host = new CrmHost(_db.App());
        using var scope = host.Services.CreateScope();
        var http = HandlerContext(scope.ServiceProvider, new InvalidOperationException("Simulated server fault."));

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => LoginHandlerAsync(scope.ServiceProvider, http));

        Assert.Equal("Simulated server fault.", thrown.Message);
    }

    private static DefaultHttpContext HandlerContext(IServiceProvider services, Exception readError)
    {
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Method = HttpMethods.Post;
        http.Request.ContentType = "application/json";
        http.Request.Body = new FailingStream(Encoding.UTF8.GetBytes("{\"userName\":\"x"), readError);
        return http;
    }

    private static Task<IResult> LoginHandlerAsync(IServiceProvider services, HttpContext http) =>
        AuthEndpoints.LoginAsync(
            http,
            services.GetRequiredService<UserManager<AliasUser>>(),
            services.GetRequiredService<LoginTimingEqualizer>(),
            services.GetRequiredService<LoginAccountRateLimiter>(),
            services.GetRequiredService<CoreDbContext>(),
            services.GetRequiredService<IAuditWriter>(),
            services.GetRequiredService<TimeProvider>());

    private static HttpClient NewHttp(CrmHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

    private async Task<(CrmHost Host, TestUser User)> HostWithUserAsync(Action<IServiceCollection>? testServices = null)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, reader));
        return (new CrmHost(_db.App(), testServices), user);
    }
}

/// <summary>A read-only, non-seekable stream (no length), so <see cref="StreamContent"/> sends no Content-Length.</summary>
internal sealed class NonSeekableStream : Stream
{
    private readonly byte[] _data;

    public NonSeekableStream(byte[] data) => _data = data;

    private int _position;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = Math.Min(count, _data.Length - _position);
        Array.Copy(_data, _position, buffer, offset, n);
        _position += n;
        return n;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        Task.FromResult(Read(buffer, offset, count));

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var chunk = new byte[buffer.Length];
        var n = Read(chunk, 0, chunk.Length);
        chunk.AsSpan(0, n).CopyTo(buffer.Span);
        return ValueTask.FromResult(n);
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>Returns <paramref name="prefix"/>, then fails every further read with <paramref name="error"/>.</summary>
internal sealed class FailingStream : Stream
{
    private readonly byte[] _prefix;
    private readonly Exception _error;

    public FailingStream(byte[] prefix, Exception error)
    {
        _prefix = prefix;
        _error = error;
    }

    private bool _sent;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_sent)
        {
            throw _error;
        }

        _sent = true;
        var n = Math.Min(count, _prefix.Length);
        Array.Copy(_prefix, 0, buffer, offset, n);
        return n;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        Task.FromResult(Read(buffer, offset, count));

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var chunk = new byte[buffer.Length];
        var n = Read(chunk, 0, chunk.Length);
        chunk.AsSpan(0, n).CopyTo(buffer.Span);
        return ValueTask.FromResult(n);
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>Records the Content-Length the host received for one path (runs before the host's own middleware).</summary>
internal sealed class RequestShapeCapture : IStartupFilter
{
    private readonly string _path;

    public RequestShapeCapture(string path) => _path = path;

    public bool Captured { get; private set; }

    public long? ContentLength { get; private set; }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, nextMiddleware) =>
        {
            if (context.Request.Path.Equals(_path, StringComparison.OrdinalIgnoreCase))
            {
                Captured = true;
                ContentLength = context.Request.ContentLength;
            }

            await nextMiddleware(context);
        });
        next(app);
    };
}
