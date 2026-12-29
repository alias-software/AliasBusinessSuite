using System.Text.Json;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Audit of a sync end to end (T06b brief item 2, T04 item 7, ADR-0006): <c>system:connect</c> rows by query and through the
/// audit API, the user's start row, and the credential in no response, row or log line.
/// </summary>
public sealed class SyncHttpAuditTests
{
    private readonly PostgresFixture _db;

    public SyncHttpAuditTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-11 HTTP created and updated accounts are audited as system:connect with the run id as correlation id, in the table and through the audit API")]
    public async Task SyncChangesAreAuditedAsSystemConnect()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var (created, _) = await s.RunOkAsync(connection);
        var account = (await s.Data.LinkedAccountAsync(connection, "C0003")).ToString("D");
        s.Erp.Change("C0003", MockErp.Fields.City, "Oujda", MockErp.FixtureBase.AddHours(1));
        s.Erp.Change("C0003", MockErp.Fields.Email, "nouveau@mock-erp.example", MockErp.FixtureBase.AddHours(1));
        var (updated, _) = await s.RunOkAsync(connection);
        Assert.Equal(1, ConnectApi.Counter(updated, "updated"));

        var creations = await AuditData.RowsAsync(_db.Admin(), "crm.account.created", companyId: s.Company);
        Assert.Equal(s.Erp.Customers.Count, creations.Count);
        Assert.All(creations, r => AssertSystemRow(r, ConnectApi.Id(created)));
        var update = Assert.Single(await AuditData.RowsAsync(_db.Admin(), "crm.account.updated", companyId: s.Company));
        AssertSystemRow(update, ConnectApi.Id(updated));
        Assert.Equal(account, update.ObjectId);

        using var response = await s.Client.SendAsync(
            HttpMethod.Get, $"{AuditContract.AuditEvents}?objectId={account}&pageSize=100", company: s.Company);
        using var json = await Api.AssertOkJsonAsync(response);
        var events = json.RootElement.GetProperty("items").EnumerateArray()
            .Where(e => e.GetProperty("objectType").GetString() == "crm.account")
            .ToDictionary(e => e.GetProperty("action").GetString()!);
        Assert.Equal(2, events.Count);
        Assert.All(events.Values, e =>
        {
            Assert.Equal(AuditContract.SystemConnectActor, e.GetProperty("actorDisplay").GetString());
            Assert.Equal(JsonValueKind.Null, e.GetProperty("actorId").ValueKind);
        });
        var apiUpdate = events["crm.account.updated"];
        Assert.Equal(ConnectApi.Id(updated).ToString("D"), apiUpdate.GetProperty("correlationId").GetString());
        var changes = apiUpdate.GetProperty("changes");
        Assert.Equal("Fès", changes.GetProperty("city").GetProperty("before").GetString());
        Assert.Equal("Oujda", changes.GetProperty("city").GetProperty("after").GetString());
        Assert.Equal("""{"changed":true}""", changes.GetProperty("email").GetRawText().Replace(" ", string.Empty, StringComparison.Ordinal));

        var all = string.Join('\n', creations.Append(update).Select(r => r.Changes));
        Assert.DoesNotContain("@mock-erp.example", all, StringComparison.Ordinal);
        Assert.DoesNotContain("+212", all, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-11 HTTP one connect.sync_run.started row records the user, the company, the run and the request's trace id")]
    public async Task StartIsAuditedForTheUser()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var (traceParent, traceId) = AuditData.NewTraceParent();
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        headers.Add("traceparent", traceParent);

        using var response = await s.Client.SendAsync(
            HttpMethod.Post, ConnectContract.SyncRuns, ConnectApi.Body(connection), s.Company, headers: headers);

        var (run, _) = await ConnectApi.AssertRunCreatedAsync(response);
        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company));
        Assert.Equal(s.User.Id, row.ActorId);
        Assert.Equal(s.User.UserName, row.ActorDisplay);
        Assert.Equal(ConnectContract.RunObjectType, row.ObjectType);
        Assert.Equal(ConnectApi.Id(run).ToString("D"), row.ObjectId);
        Assert.Equal("success", row.Outcome);
        Assert.Equal(traceId, row.CorrelationId);
    }

    [Fact(DisplayName = "AT-M1-11 HTTP the mock credential appears in no response body or header, row or log line")]
    public async Task CredentialNeverLeaves()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var seen = new List<string>();

        // One record echoes the credential, then every call fails with an error that echoes it.
        s.Erp.Faults.LeakCredentialInto.Add("C0006");
        var partial = await CaptureAsync(await s.StartRunAsync(connection, ConnectApi.NewKey()), seen);
        Assert.Equal("partial", ConnectApi.Status(partial));
        s.Erp.Faults.UnavailableFromCall = s.Erp.CallCount + 1;
        var failed = await CaptureAsync(await s.StartRunAsync(connection, ConnectApi.NewKey()), seen);
        Assert.Equal("failed", ConnectApi.Status(failed));

        // The summary is the runtime's own text; the adapter's text, which echoes the credential, is only in the log, redacted.
        Assert.Equal("erp-call-failed: ERP call failed after 3 attempt(s) (transient error).", failed.GetProperty("errorSummary").GetString());
        const string AdapterText = "mock://erp.invalid/";
        Assert.Contains(s.Logs.Entries, e => e.Contains("ConnectRunFailed", StringComparison.Ordinal)
            && e.Contains(AdapterText, StringComparison.Ordinal) && e.Contains("[REDACTED]", StringComparison.Ordinal));
        await CaptureAsync(await ConnectApi.GetRunAsync(s.Client, s.Company, ConnectApi.Id(failed)), seen);
        await CaptureAsync(await s.Client.SendAsync(HttpMethod.Get, ConnectContract.Connections, company: s.Company), seen);

        // Not vacuous: the credential was used.
        Assert.Equal(s.Erp.Customers.Count - 1, await s.Data.AccountCountAsync());

        seen.Add(await s.Data.DumpCompanyRowsAsync());
        seen.AddRange(await Sql.ColumnAsync(
            _db.Admin(), "SELECT row_to_json(r)::text FROM core.idempotency_records r WHERE company_id = @c", ("c", s.Company)));
        Assert.DoesNotContain(seen, text => text.Contains(AdapterText, StringComparison.Ordinal));
        seen.Add(s.Logs.AllText);
        var json = JsonEncodedText.Encode(s.Data.Credential).ToString();
        var forms = new[]
        {
            s.Data.Credential,
            Uri.EscapeDataString(s.Data.Credential),
            json, // as System.Text.Json writes '+'
            json.Replace("\\", "\\\\", StringComparison.Ordinal) // the same inside row_to_json
        };
        foreach (var form in forms)
        {
            Assert.DoesNotContain(seen, text => text.Contains(form, StringComparison.Ordinal));
        }
    }

    private static void AssertSystemRow(Audit.AuditRow row, Guid runId)
    {
        Assert.Equal(AuditContract.SystemConnectActor, row.ActorDisplay);
        Assert.Null(row.ActorId);
        Assert.Null(row.ClientIp);
        Assert.Equal("success", row.Outcome);
        Assert.Equal(runId.ToString("D"), row.CorrelationId);
    }

    /// <summary>Keeps the headers and body of a successful response; returns the body.</summary>
    private static async Task<JsonElement> CaptureAsync(HttpResponseMessage response, List<string> seen)
    {
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(response.IsSuccessStatusCode, $"expected success, got {(int)response.StatusCode}: {body}");
            seen.Add(response.Headers.ToString() + response.Content.Headers);
            seen.Add(body);
            using var json = JsonDocument.Parse(body);
            return json.RootElement.Clone();
        }
    }
}
