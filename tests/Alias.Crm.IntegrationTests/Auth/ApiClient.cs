using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// HTTP client for one browser-like session against a <see cref="CrmHost"/>: base address <c>https://localhost</c>
/// (Secure cookies), a manual cookie jar (so a session can be replayed after logout or carried to a restarted host), the
/// antiforgery request token, and a distinct remote IP per client (login rate limits are partitioned per IP).
/// </summary>
internal sealed class ApiClient : IDisposable
{
    private static int _nextAddress;

    private readonly HttpClient _http;

    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

    private ApiClient(HttpClient http, IPAddress remoteIp)
    {
        _http = http;
        RemoteIp = remoteIp;
    }

    public IPAddress RemoteIp { get; }

    /// <summary>Antiforgery request token sent in <see cref="AuthContract.AntiforgeryHeader"/> on state-changing requests.</summary>
    public string? AntiforgeryToken { get; set; }

    public IReadOnlyDictionary<string, string> Cookies => _cookies;

    public static ApiClient For(WebApplicationFactory<Program> host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var n = Interlocked.Increment(ref _nextAddress);
        var ip = new IPAddress(new byte[] { 10, 77, (byte)(n >> 8), (byte)n });
        var handler = host.Server.CreateHandler(context => context.Connection.RemoteIpAddress = ip);
        return new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://localhost") }, ip);
    }

    /// <summary>Copies the browser state of another client (same browser, e.g. a stolen copy or after a host restart).</summary>
    public void ImportSession(ApiClient other)
    {
        ArgumentNullException.ThrowIfNull(other);
        ImportSession(other.ExportSession());
    }

    public void ImportSession(BrowserState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        foreach (var (name, value) in state.Cookies)
        {
            _cookies[name] = value;
        }

        AntiforgeryToken = state.AntiforgeryToken;
        LoginCookieNames = state.LoginCookieNames;
    }

    /// <summary>Snapshot of the cookies, antiforgery token and session cookie names (outlives the client and its host).</summary>
    public BrowserState ExportSession() =>
        new(new Dictionary<string, string>(_cookies, StringComparer.Ordinal), AntiforgeryToken, LoginCookieNames);

    /// <summary>Names of the cookies set by the last successful login (the session cookie, possibly chunked).</summary>
    public IReadOnlySet<string> LoginCookieNames { get; private set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Drops every cookie except those set by login (e.g. to send a request token without its antiforgery cookie).</summary>
    public void KeepOnlyLoginCookies()
    {
        foreach (var name in _cookies.Keys.Where(n => !LoginCookieNames.Contains(n)).ToList())
        {
            _cookies.Remove(name);
        }
    }

    public Task<HttpResponseMessage> LoginAsync(string userName, string password) =>
        SendAsync(HttpMethod.Post, AuthContract.Login, new LoginBody(userName, password), antiforgery: false);

    public async Task LoginOkAsync(TestUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        using var response = await LoginAsync(user.UserName, user.Password);
        Assert.True(
            response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent,
            $"login of a valid synthetic user returned {(int)response.StatusCode}");
        LoginCookieNames = SetCookieHeaders(response)
            .Select(c => c.Split(';', 2)[0].Split('=', 2)[0].Trim())
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Logs in and fetches the antiforgery token (the SPA's start sequence).</summary>
    public async Task StartSessionAsync(TestUser user)
    {
        await LoginOkAsync(user);
        await FetchAntiforgeryTokenAsync();
    }

    public async Task<string> FetchAntiforgeryTokenAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, AuthContract.Antiforgery);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(AuthContract.AntiforgeryHeader, json.RootElement.GetProperty("headerName").GetString());
        var token = json.RootElement.GetProperty("requestToken").GetString();
        Assert.False(string.IsNullOrEmpty(token));
        AntiforgeryToken = token;
        return token;
    }

    public Task<HttpResponseMessage> MeAsync(Guid? company = null) => SendAsync(HttpMethod.Get, AuthContract.Me, company: company);

    public Task<HttpResponseMessage> LogoutAsync() => SendAsync(HttpMethod.Post, AuthContract.Logout);

    public Task<HttpResponseMessage> RevokeSessionsAsync(Guid userId, Guid? company) =>
        SendAsync(HttpMethod.Post, AuthContract.RevokeSessions(userId), company: company);

    /// <summary>
    /// Sends a request with the jar's cookies. <paramref name="antiforgery"/> adds the stored token (if any);
    /// <paramref name="antiforgeryToken"/> sends that exact value instead; <paramref name="rawCompanyHeader"/> sends an
    /// unvalidated header value; <paramref name="headers"/> adds further request headers unvalidated (e.g.
    /// <c>traceparent</c>, <c>X-Forwarded-For</c>).
    /// </summary>
    public Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        Guid? company = null,
        bool antiforgery = true,
        string? antiforgeryToken = null,
        string? rawCompanyHeader = null,
        IReadOnlyDictionary<string, string>? headers = null) =>
        SendContentAsync(
            method,
            path,
            body is null ? null : JsonContent.Create(body, body.GetType()),
            company,
            antiforgery,
            antiforgeryToken,
            rawCompanyHeader,
            headers?.ToList());

    /// <summary>
    /// Like <see cref="SendAsync"/> with an exact request body (e.g. raw or malformed JSON, another media type) and
    /// headers given as a list, so that one header can be sent with several values (T05 <c>Idempotency-Key</c> tests).
    /// The content is disposed with the request.
    /// </summary>
    public async Task<HttpResponseMessage> SendContentAsync(
        HttpMethod method,
        string path,
        HttpContent? content,
        Guid? company = null,
        bool antiforgery = true,
        string? antiforgeryToken = null,
        string? rawCompanyHeader = null,
        IReadOnlyList<KeyValuePair<string, string>>? headers = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        foreach (var (name, value) in headers ?? new List<KeyValuePair<string, string>>())
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        request.Content = content;

        if (_cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", _cookies.Select(c => c.Key + "=" + c.Value)));
        }

        if (company is { } companyId)
        {
            request.Headers.Add(AuthContract.CompanyHeader, companyId.ToString("D"));
        }

        if (rawCompanyHeader is not null)
        {
            request.Headers.TryAddWithoutValidation(AuthContract.CompanyHeader, rawCompanyHeader);
        }

        var token = antiforgeryToken ?? (antiforgery ? AntiforgeryToken : null);
        if (token is not null)
        {
            request.Headers.TryAddWithoutValidation(AuthContract.AntiforgeryHeader, token);
        }

        var response = await _http.SendAsync(request, TestContext.Current.CancellationToken);
        foreach (var setCookie in SetCookieHeaders(response))
        {
            var pair = setCookie.Split(';', 2)[0];
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            var name = pair[..eq].Trim();
            var value = pair[(eq + 1)..].Trim();
            if (value.Length == 0 || setCookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase))
            {
                _cookies.Remove(name);
            }
            else
            {
                _cookies[name] = value;
            }
        }

        return response;
    }

    public static IReadOnlyList<string> SetCookieHeaders(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : new List<string>();
    }

    public void Dispose() => _http.Dispose();

    private sealed record LoginBody(string UserName, string Password);
}

/// <summary>What a browser keeps between requests: cookies, the antiforgery request token, the session cookie names.</summary>
internal sealed record BrowserState(
    IReadOnlyDictionary<string, string> Cookies,
    string? AntiforgeryToken,
    IReadOnlySet<string> LoginCookieNames);

/// <summary>Response assertions shared by the T03 tests (ADR-0008 problem details).</summary>
internal static class Api
{
    /// <summary>Asserts status + <c>application/problem+json</c> + no stack trace; returns the parsed body.</summary>
    public static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        ArgumentNullException.ThrowIfNull(response);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(expected == response.StatusCode, $"expected {(int)expected}, got {(int)response.StatusCode}: {body}");
        Assert.Equal(AuthContract.ProblemJson, response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("   at ", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        var json = JsonDocument.Parse(body);
        Assert.Equal((int)expected, json.RootElement.GetProperty("status").GetInt32());
        return json;
    }

    /// <summary>
    /// <see cref="AssertProblemAsync(HttpResponseMessage, HttpStatusCode)"/> plus the pinned problem type of
    /// <see cref="AuthContract.Problems"/>: exact <c>type</c>, exact <c>messageKey</c>, a non-empty <c>traceId</c>.
    /// </summary>
    public static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, AuthContract.ProblemType expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var json = await AssertProblemAsync(response, (HttpStatusCode)expected.Status);
        var root = json.RootElement;
        Assert.Equal(expected.Type, root.TryGetProperty("type", out var type) ? type.GetString() : null);
        Assert.Equal(expected.MessageKey, root.TryGetProperty("messageKey", out var key) ? key.GetString() : null);
        Assert.False(
            string.IsNullOrEmpty(root.TryGetProperty("traceId", out var trace) ? trace.GetString() : null),
            "problem without traceId");
        return json;
    }

    public static async Task<JsonDocument> AssertOkJsonAsync(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"expected 200, got {(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body);
    }

    /// <summary>Permissions listed by <c>/auth/me</c> for one company (empty when the company is not listed).</summary>
    public static IReadOnlyList<string> PermissionsIn(JsonDocument me, Guid companyId)
    {
        ArgumentNullException.ThrowIfNull(me);
        foreach (var membership in me.RootElement.GetProperty("memberships").EnumerateArray())
        {
            if (membership.GetProperty("companyId").GetGuid() == companyId)
            {
                return membership.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()!).ToList();
            }
        }

        return Array.Empty<string>();
    }
}
