using System.Net;
using System.Text.Json;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// AT-M1-11 over HTTP (T06b brief items 1 and 6): start, read back, idempotent start, run lifetime and request validation of
/// <c>POST/GET /api/v1/connect/sync-runs</c>. Real host, mock ERP, PostgreSQL 18.
/// </summary>
public sealed class SyncHttpRunTests
{
    private readonly PostgresFixture _db;

    public SyncHttpRunTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-11 HTTP the first start creates every fixture account, a second start creates none")]
    public async Task FirstStartCreatesSecondCreatesNone()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var n = s.Erp.Customers.Count;

        var (first, _) = await s.RunOkAsync(connection);
        var (second, _) = await s.RunOkAsync(connection);

        Assert.Equal("succeeded", ConnectApi.Status(first));
        Assert.Equal(connection, first.GetProperty("connectionId").GetGuid());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("errorSummary").ValueKind);
        Assert.Equal(n, ConnectApi.Counter(first, "read"));
        Assert.Equal(n, ConnectApi.Counter(first, "created"));
        Assert.Equal(0, ConnectApi.Counter(first, "deadLettered"));
        Assert.Equal("succeeded", ConnectApi.Status(second));
        Assert.Equal(0, ConnectApi.Counter(second, "created"));
        Assert.Equal(0, ConnectApi.Counter(second, "updated"));
        Assert.Equal(ConnectApi.Counter(second, "read"), ConnectApi.Counter(second, "unchanged"));
        Assert.NotEqual(ConnectApi.Id(first), ConnectApi.Id(second));
        Assert.Equal(n, await s.Data.AccountCountAsync());
        Assert.All(await s.RunsAsync(connection), r => Assert.Equal(s.User.Id, r.TriggeredBy));
    }

    [Fact(DisplayName = "AT-M1-11 HTTP GET returns the run record of the start response")]
    public async Task GetReturnsTheRunRecord()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var (run, _) = await s.RunOkAsync(await s.ConnectionAsync());

        using var response = await ConnectApi.GetRunAsync(s.Client, s.Company, ConnectApi.Id(run));

        using var read = await Api.AssertOkJsonAsync(response);
        ConnectApi.AssertRunShape(read.RootElement);
        Assert.True(JsonElement.DeepEquals(run, read.RootElement), $"POST {run.GetRawText()} / GET {read.RootElement.GetRawText()}");
    }

    [Fact(DisplayName = "AT-M1-11 HTTP a rejected record gives 201 with status partial and the deadLettered counter")]
    public async Task PartialRunIs201()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        s.Erp.Change("C0009", MockErp.Fields.Ice, "invalide", MockErp.FixtureBase.AddMinutes(9));

        var (run, _) = await s.RunOkAsync(connection);

        Assert.Equal("partial", ConnectApi.Status(run));
        Assert.Equal(1, ConnectApi.Counter(run, "deadLettered"));
        Assert.Equal(s.Erp.Customers.Count - 1, ConnectApi.Counter(run, "created"));
        Assert.Equal(JsonValueKind.String, run.GetProperty("errorSummary").ValueKind);
    }

    [Fact(DisplayName = "AT-M1-11 HTTP replaying the Idempotency-Key returns the same 201 body and Location and starts no second run")]
    public async Task ReplayStartsNoSecondRun()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var key = ConnectApi.NewKey();

        var (_, first) = await s.RunOkAsync(connection, key);
        var calls = s.Erp.CallCount;
        var (_, replay) = await s.RunOkAsync(connection, key);

        Assert.Equal(first, replay);
        Assert.Equal(calls, s.Erp.CallCount);
        Assert.Single(await s.RunsAsync(connection));
        Assert.Single(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company));
        Assert.Equal(1, await RecordCountAsync(s, key));
    }

    [Fact(DisplayName = "AT-M1-11 HTTP a failed run is 201 with status failed and is replayed; a new key starts a new run that succeeds")]
    public async Task FailedRunIsStoredAndReplayed()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var key = ConnectApi.NewKey();
        s.Erp.Faults.UnavailableFromCall = 1;

        var (failed, text) = await s.RunOkAsync(connection, key);

        Assert.Equal("failed", ConnectApi.Status(failed));
        Assert.Equal(3, s.Erp.CallCount);
        Assert.Equal(0, await s.Data.AccountCountAsync());

        s.Erp.Faults.UnavailableFromCall = null;
        Assert.Equal(text, (await s.RunOkAsync(connection, key)).Text);
        Assert.Equal(3, s.Erp.CallCount);
        Assert.Equal("succeeded", ConnectApi.Status((await s.RunOkAsync(connection, ConnectApi.NewKey())).Run));
        Assert.Equal(s.Erp.Customers.Count, await s.Data.AccountCountAsync());
    }

    [Fact(DisplayName = "AT-M1-11 HTTP the same Idempotency-Key with another body is 422 and starts nothing")]
    public async Task SameKeyOtherBodyIs422()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var other = await s.ConnectionAsync();
        var key = ConnectApi.NewKey();
        await s.RunOkAsync(connection, key);

        using var response = await s.StartRunAsync(other, key);

        using var problem = await Api.AssertProblemAsync(response, ConnectContract.Problems.IdempotencyKeyReused);
        Assert.Empty(await s.RunsAsync(other));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-11 HTTP a client disconnect does not interrupt the run, and a retry with the same key returns its record")]
    public async Task ClientDisconnectDoesNotInterruptTheRun()
    {
        await using var s = await ConnectSession.StartAsync(_db, ConnectApi.HeldCalls);
        var connection = await s.ConnectionAsync();
        var key = ConnectApi.NewKey();
        var body = JsonSerializer.Serialize(ConnectApi.Body(connection));
        var hold = new TaskCompletionSource();
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        using var browser = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var request = ConnectApi.PostRawAsync(s, body, key, browser.Token);
        try
        {
            await s.WaitForErpCallAsync(1, request);
            await browser.CancelAsync();

            // The server knows that the client is gone while the ERP call is still held, so the rest of the run is done
            // without a client.
            await s.ClientGone.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal("running", Assert.Single(await s.RunsAsync(connection)).Status);
        }
        finally
        {
            hold.TrySetResult();
        }

        // The in-memory server ends the cancelled call only when the server has finished: await it after the release.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        var run = await WaitForEndAsync(s, connection);
        Assert.Equal("succeeded", run.Status);
        Assert.Equal(s.Erp.Customers.Count, run.Created);

        // The idempotency record is completed just after the run: wait for it, then replay.
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await RecordCountAsync(s, key) == 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "the idempotency record was not completed within 30 s");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        using var retry = await ConnectApi.PostRawAsync(s, body, key, TestContext.Current.CancellationToken);
        var (replayed, _) = await ConnectApi.AssertRunCreatedAsync(retry);
        Assert.Equal(run.Id, ConnectApi.Id(replayed));
        Assert.Single(await s.RunsAsync(connection));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-11 HTTP a run reaching the maximum duration ends interrupted with 201, and the next start completes")]
    public async Task MaximumDurationInterruptsTheRun()
    {
        await using var s = await ConnectSession.StartAsync(
            _db,
            ConnectApi.HeldCalls.Append((ConnectContract.Settings.MaxDuration, "00:00:03")).ToArray());
        var connection = await s.ConnectionAsync();
        var hold = new TaskCompletionSource();
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        try
        {
            using var response = await s.StartRunAsync(connection).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            var (run, _) = await ConnectApi.AssertRunCreatedAsync(response);
            Assert.Equal("interrupted", ConnectApi.Status(run));
            Assert.Equal(0, await s.Data.AccountCountAsync());
        }
        finally
        {
            hold.TrySetResult();
        }

        // Not 201-and-succeeded asserted here: a slow machine may hit the short limit again; the lease must be free.
        using var next = await s.StartRunAsync(connection);
        await ConnectApi.AssertRunCreatedAsync(next);
    }

    [Theory(DisplayName = "AT-M1-11 HTTP invalid start fields are 400 validation-failed in the list form and start nothing")]
    [InlineData("{\"object\":\"customers\"}", "connectionId", ConnectContract.Keys.Required)]
    [InlineData("{\"connectionId\":null,\"object\":\"customers\"}", "connectionId", ConnectContract.Keys.Required)]
    [InlineData("{\"connectionId\":\"$ID\"}", "object", ConnectContract.Keys.Required)]
    [InlineData("{\"connectionId\":\"$ID\",\"object\":\"suppliers\"}", "object", ConnectContract.Keys.ObjectUnsupported)]
    [InlineData("{\"connectionId\":\"$ID\",\"object\":\"Customers\"}", "object", ConnectContract.Keys.ObjectUnsupported)]
    public async Task InvalidFieldsAre400(string template, string field, string messageKey)
    {
        ArgumentNullException.ThrowIfNull(template);
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var json = template.Replace("$ID", connection.ToString("D"), StringComparison.Ordinal);

        using var response = await ConnectApi.PostRawAsync(s, json, null, TestContext.Current.CancellationToken);

        await ConnectApi.AssertFieldErrorAsync(response, field, messageKey);
        await AssertNothingStartedAsync(s, connection);
    }

    [Theory(DisplayName = "AT-M1-11 HTTP a malformed start body is a 400 validation-failed problem and starts nothing")]
    [InlineData("{\"connectionId\":")]
    [InlineData("[]")]
    [InlineData("{\"connectionId\":\"pas-un-uuid\",\"object\":\"customers\"}")]
    [InlineData("{\"connectionId\":42,\"object\":\"customers\"}")]
    public async Task MalformedBodyIs400(string json)
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();

        using var response = await ConnectApi.PostRawAsync(s, json, null, TestContext.Current.CancellationToken);

        using var problem = await Api.AssertProblemAsync(response, ConnectContract.Problems.MalformedBody);
        await AssertNothingStartedAsync(s, connection);
    }

    private async Task AssertNothingStartedAsync(ConnectSession s, Guid connection)
    {
        Assert.Empty(await s.RunsAsync(connection));
        Assert.Equal(0, s.Erp.CallCount);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company));
    }

    private static async Task<RunRow> WaitForEndAsync(ConnectSession s, Guid connection)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var run = Assert.Single(await s.RunsAsync(connection));
            if (run.Status != "running")
            {
                return run;
            }

            Assert.True(DateTime.UtcNow < deadline, "the run did not end within 30 s");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    private Task<long> RecordCountAsync(ConnectSession s, string key) =>
        Sql.ScalarAsync<long>(
            _db.Admin(),
            """
            SELECT count(*) FROM core.idempotency_records
            WHERE company_id = @c AND principal_id = @u AND operation = @o AND key = @k AND response_status_code = 201
            """,
            ("c", s.Company),
            ("u", s.User.Id),
            ("o", ConnectContract.StartOperation),
            ("k", key));
}
