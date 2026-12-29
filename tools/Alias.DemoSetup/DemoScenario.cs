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
public sealed class DemoScenario : IDisposable
{
    private const string Atlas = "Atlas Démo SARL";

    // A sync answers when the run is over: at most 5 minutes (Connect:SyncRuns:MaxDuration), plus a margin.
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(6);

    private readonly HttpClient _client;
    private readonly string _password;

    /// <param name="address">Address of the host. The certificate is verified: <c>SSL_CERT_FILE</c> names the demo's own.</param>
    /// <param name="handler">Owned by this instance.</param>
    /// <param name="password">The demo password.</param>
    public DemoScenario(Uri address, HttpMessageHandler handler, string password)
    {
        _client = new HttpClient(handler) { BaseAddress = address, Timeout = RequestTimeout };
        _password = password;
    }

    public void Dispose() => _client.Dispose();

    /// <summary>Runs <c>sync</c> or <c>audit</c>. Exit code 0 only when every part went as the runbook says.</summary>
    public async Task<int> RunAsync(string step, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        string problem;
        try
        {
            if (step == "audit")
            {
                await AuditAsync(output).ConfigureAwait(false);
                return 0;
            }

            return await SyncAsync(output, error).ConfigureAwait(false) ? 0 : 1;
        }
        catch (HttpRequestException ex)
        {
            problem = ex.Message;
        }
        catch (TaskCanceledException)
        {
            problem = string.Create(CultureInfo.InvariantCulture, $"no answer within {RequestTimeout.TotalMinutes} minutes.");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            problem = "the answer does not have the expected content.";
        }

        await error.WriteLineAsync("The demo did not answer as expected: " + problem).ConfigureAwait(false);
        return 1;
    }

    /// <summary>One start refused for lack of permission, then one real run, only if the first was refused.</summary>
    private async Task<bool> SyncAsync(TextWriter output, TextWriter error)
    {
        using (var refused = await StartSyncAsync("read.only").ConfigureAwait(false))
        {
            if (refused.StatusCode != HttpStatusCode.Forbidden)
            {
                await error.WriteLineAsync(string.Create(
                    CultureInfo.InvariantCulture,
                    $"read.only: NOT refused as it must be (answer {(int)refused.StatusCode}). Nothing more was started.")).ConfigureAwait(false);
                return false;
            }
        }

        await output.WriteLineAsync("read.only: refused, as expected (this role may not start a sync).").ConfigureAwait(false);

        using var response = await StartSyncAsync("tenant.admin").ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var run = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        var status = run.GetProperty("status").GetString();
        if (status != "succeeded")
        {
            await error.WriteLineAsync($"tenant.admin: sync of {Atlas} ended as '{status}': {run.GetProperty("errorSummary").GetString() ?? "no summary"}")
                .ConfigureAwait(false);
            return false;
        }

        var counters = run.GetProperty("counters");
        await output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"tenant.admin: sync of {Atlas} succeeded: {counters.GetProperty("created")} created, "
            + $"{counters.GetProperty("updated")} updated, {counters.GetProperty("unchanged")} unchanged.")).ConfigureAwait(false);
        return true;
    }

    private async Task AuditAsync(TextWriter output)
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
