using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Alias.Seed;

namespace Alias.DemoSetup;

/// <summary>
/// The two parts of the M1 demo that have no screen: the mock ERP sync and the audit trail. It goes through the public
/// API with a demo user, like a browser, and has no other access.
/// </summary>
internal sealed class DemoScenario : IDisposable
{
    private const string Atlas = "Atlas Démo SARL";

    private readonly HttpClient _client;
    private readonly string _password;

    public DemoScenario(Uri address, string password)
    {
        // The certificate is verified: SSL_CERT_FILE names the demo's own.
        _client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { BaseAddress = address };
        _password = password;
    }

    public void Dispose() => _client.Dispose();

    /// <summary>One start refused for lack of permission, then one real run.</summary>
    public async Task SyncAsync(TextWriter output)
    {
        using (var refused = await StartSyncAsync("read.only").ConfigureAwait(false))
        {
            await output.WriteLineAsync(refused.StatusCode == HttpStatusCode.Forbidden
                ? "read.only: refused, as expected (this role may not start a sync)."
                : $"read.only: UNEXPECTED answer {(int)refused.StatusCode}.").ConfigureAwait(false);
        }

        using var response = await StartSyncAsync("tenant.admin").ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var run = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        var counters = run.GetProperty("counters");
        await output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"tenant.admin: sync of {Atlas} {run.GetProperty("status")}: {counters.GetProperty("created")} created, "
            + $"{counters.GetProperty("updated")} updated, {counters.GetProperty("unchanged")} unchanged.")).ConfigureAwait(false);
    }

    public async Task AuditAsync(TextWriter output)
    {
        await SignInAsync("tenant.admin").ConfigureAwait(false);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/core/audit-events?pageSize=20");
        request.Headers.Add("X-Alias-Company", SyntheticSeeder.AtlasCompanyId.ToString());
        using var response = await _client.SendAsync(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        await output.WriteLineAsync($"Latest audit events of {Atlas} (time in UTC):").ConfigureAwait(false);
        foreach (var item in page.GetProperty("items").EnumerateArray())
        {
            await output.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"{item.GetProperty("occurredAt").GetDateTimeOffset():yyyy-MM-dd HH:mm:ss}  {item.GetProperty("outcome").GetString(),-8} "
                + $"{item.GetProperty("action").GetString(),-32} {item.GetProperty("actorDisplay").GetString()}")).ConfigureAwait(false);
        }

        await SignOutAsync().ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> StartSyncAsync(string user)
    {
        await SignInAsync(user).ConfigureAwait(false);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/connect/sync-runs")
        {
            Content = JsonContent.Create(new { connectionId = SyntheticSeeder.AtlasConnectionId, @object = "customers" })
        };
        request.Headers.Add("X-Alias-Company", SyntheticSeeder.AtlasCompanyId.ToString());
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await AddAntiforgeryTokenAsync(request).ConfigureAwait(false);
        var response = await _client.SendAsync(request).ConfigureAwait(false);
        await SignOutAsync().ConfigureAwait(false);
        return response;
    }

    private async Task SignInAsync(string user)
    {
        using var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { userName = user + "@demo.alias.example", password = _password }).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private async Task SignOutAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        await AddAntiforgeryTokenAsync(request).ConfigureAwait(false);
        using var response = await _client.SendAsync(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private async Task AddAntiforgeryTokenAsync(HttpRequestMessage request)
    {
        var token = await _client.GetFromJsonAsync<JsonElement>("/api/v1/auth/antiforgery").ConfigureAwait(false);
        request.Headers.Add(token.GetProperty("headerName").GetString()!, token.GetProperty("requestToken").GetString());
    }
}
