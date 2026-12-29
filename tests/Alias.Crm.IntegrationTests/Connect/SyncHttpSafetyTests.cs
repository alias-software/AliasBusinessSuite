using System.Net;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// AT-M1-19 over HTTP (T06b brief items 1, 4 and 6): one run per connection, company isolation of start and read, and the
/// F8 gates (enablement on lease renewal, lock and statement timeouts). Real host, mock ERP, PostgreSQL 18.
/// </summary>
public sealed class SyncHttpSafetyTests
{
    private const string AfterPage1 = "2026-11-02T08:05:00.0000000+00:00|C0005";

    private const string AfterAll = "2026-11-02T08:12:00.0000000+00:00|C0012";

    private readonly PostgresFixture _db;

    public SyncHttpSafetyTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 HTTP a start while a run holds the lease is 409 with its activeRunId, and that 409 is not stored under the key")]
    public async Task StartWhileRunningIs409()
    {
        await using var s = await ConnectSession.StartAsync(_db, ConnectApi.HeldCalls);
        var connection = await s.ConnectionAsync();
        var key = ConnectApi.NewKey();
        var hold = new TaskCompletionSource();
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        using var second = s.CopyClient();
        var running = s.StartRunAsync(connection);
        Guid activeRunId;
        try
        {
            await s.WaitForErpCallAsync(1, running);
            using var refused = await s.StartRunAsync(connection, key, second);
            activeRunId = await ConnectApi.AssertAlreadyRunningAsync(refused);
            Assert.Equal(Assert.Single(await s.RunsAsync(connection)).Id, activeRunId);
        }
        finally
        {
            hold.TrySetResult();
        }

        using var response = await running.WaitAsync(TestContext.Current.CancellationToken);
        var (run, _) = await ConnectApi.AssertRunCreatedAsync(response);
        Assert.Equal(activeRunId, ConnectApi.Id(run));
        Assert.Equal("succeeded", ConnectApi.Status(run));

        // The key of the refused start is free: the retry starts a run of its own.
        var (retry, _) = await s.RunOkAsync(connection, key);
        Assert.NotEqual(activeRunId, ConnectApi.Id(retry));
        Assert.Equal(2, (await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company)).Count);
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 HTTP concurrent starts on one connection give one 201 and 409 with the same activeRunId for the others")]
    public async Task ConcurrentStartsGiveOneRun()
    {
        const int N = 5;
        await using var s = await ConnectSession.StartAsync(_db, ConnectApi.HeldCalls);
        var connection = await s.ConnectionAsync();
        var hold = new TaskCompletionSource();
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        var clients = Enumerable.Range(0, N).Select(_ => s.CopyClient()).ToList();
        var starts = clients.Select(c => s.StartRunAsync(connection, client: c)).ToList();
        try
        {
            // The winner is held in the ERP: the others must answer while it runs.
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (starts.Count(t => t.IsCompleted) < N - 1)
            {
                Assert.True(DateTime.UtcNow < deadline, "the refused starts did not answer within 30 s");
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            hold.TrySetResult();
        }

        var responses = await Task.WhenAll(starts);
        try
        {
            var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
            var (run, _) = await ConnectApi.AssertRunCreatedAsync(winner);
            foreach (var refused in responses.Where(r => r != winner))
            {
                Assert.Equal(ConnectApi.Id(run), await ConnectApi.AssertAlreadyRunningAsync(refused));
            }

            Assert.Single(await s.RunsAsync(connection));
            Assert.Equal(s.Erp.Customers.Count, await s.Data.AccountCountAsync());

            // The losers of the race left no start row (D-43: it commits with the run row or not at all).
            var started = Assert.Single(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company));
            Assert.Equal(ConnectApi.Id(run).ToString("D"), started.ObjectId);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }

            foreach (var client in clients)
            {
                client.Dispose();
            }
        }
    }

    [Fact(DisplayName = "AT-M1-19 HTTP another company's connection is the same 404 as an unknown one and starts nothing")]
    public async Task ForeignConnectionIs404()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var foreign = await s.ConnectionAsync(companyId: companyB);

        using var foreignResponse = await s.StartRunAsync(foreign);
        using var unknownResponse = await s.StartRunAsync(Guid.CreateVersion7());

        using var a = await Api.AssertProblemAsync(foreignResponse, AuthContract.Problems.NotFound);
        using var b = await Api.AssertProblemAsync(unknownResponse, AuthContract.Problems.NotFound);
        Assert.Equal(await ConnectApi.ComparableProblemAsync(unknownResponse), await ConnectApi.ComparableProblemAsync(foreignResponse));
        Assert.Empty(await s.RunsAsync(foreign));
        Assert.Equal(0, s.Erp.CallCount);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, s.User.Id));
    }

    [Fact(DisplayName = "AT-M1-19 HTTP companyId in the body is ignored: the run belongs to the active company, B's connection stays 404")]
    public async Task CompanyInBodyIsIgnored()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var own = await s.ConnectionAsync();
        var foreign = await s.ConnectionAsync(companyId: companyB);
        var ownBody = ConnectApi.Body(own);
        ownBody.Add("companyId", companyB);
        var foreignBody = ConnectApi.Body(foreign);
        foreignBody.Add("companyId", companyB);

        using var accepted = await ConnectApi.PostAsync(s.Client, s.Company, ownBody);
        using var refused = await ConnectApi.PostAsync(s.Client, s.Company, foreignBody);

        var (run, _) = await ConnectApi.AssertRunCreatedAsync(accepted);
        Assert.Equal("succeeded", ConnectApi.Status(run));
        using var problem = await Api.AssertProblemAsync(refused, AuthContract.Problems.NotFound);
        Assert.Equal(s.Company, await Sql.ScalarAsync<Guid>(
            _db.App(), "SELECT company_id FROM connect.sync_runs WHERE id = @id", ("id", ConnectApi.Id(run))));
        Assert.Equal(0, await CountAccountsAsync(companyB));
    }

    [Fact(DisplayName = "AT-M1-19 HTTP another company's run is the same 404 as an unknown one")]
    public async Task ForeignRunIs404()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var (run, _) = await s.RunOkAsync(await s.ConnectionAsync());
        var companyB = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), ConnectContract.Permission);
        var userB = await AuthData.UserAsync(_db.App(), (companyB, role));
        using var clientB = s.Host.NewClient();
        await clientB.StartSessionAsync(userB);

        using var foreignResponse = await ConnectApi.GetRunAsync(clientB, companyB, ConnectApi.Id(run));
        using var unknownResponse = await ConnectApi.GetRunAsync(clientB, companyB, Guid.CreateVersion7());

        using var a = await Api.AssertProblemAsync(foreignResponse, AuthContract.Problems.NotFound);
        using var b = await Api.AssertProblemAsync(unknownResponse, AuthContract.Problems.NotFound);
        Assert.Equal(await ConnectApi.ComparableProblemAsync(unknownResponse), await ConnectApi.ComparableProblemAsync(foreignResponse));
    }

    [Fact(DisplayName = "AT-M1-19 F-10 HTTP a sync for company A leaves every row of company B unchanged, with the same external ids and codes")]
    public async Task SyncForCompanyALeavesCompanyBUnchanged()
    {
        await using var b = await ConnectSession.StartAsync(_db);
        var connectionB = await b.ConnectionAsync();
        await b.RunOkAsync(connectionB);
        var before = await b.Data.DumpCompanyRowsAsync();
        await using var a = await ConnectSession.StartAsync(_db);
        var connectionA = await a.ConnectionAsync();
        a.Erp.Change("C0001", "city", "Ville de A", Alias.Connect.Adapters.Mock.MockErp.FixtureBase.AddMinutes(1));

        var (run, _) = await a.RunOkAsync(connectionA);

        Assert.Equal(a.Erp.Customers.Count, ConnectApi.Counter(run, "created"));
        Assert.Equal(before, await b.Data.DumpCompanyRowsAsync());
        Assert.NotEqual(await a.Data.LinkedAccountAsync(connectionA, "C0001"), await b.Data.LinkedAccountAsync(connectionB, "C0001"));
    }

    [Fact(DisplayName = "AT-M1-19 HTTP a disabled connection is 409 connection-disabled, starts nothing and is not stored under the key")]
    public async Task DisabledConnectionIs409()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync(enabled: false);
        var key = ConnectApi.NewKey();

        using var response = await s.StartRunAsync(connection, key);

        using var problem = await Api.AssertProblemAsync(response, ConnectContract.Problems.ConnectionDisabled);
        Assert.Empty(await s.RunsAsync(connection));
        Assert.Equal(0, s.Erp.CallCount);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company));
        await s.SetEnabledAsync(connection, true);
        Assert.Equal("succeeded", ConnectApi.Status((await s.RunOkAsync(connection, key)).Run));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 F8 a connection disabled mid-run stops before the next page: failed, connection-disabled, committed pages and watermark kept")]
    public async Task DisabledMidRunStopsBeforeTheNextPage()
    {
        await using var s = await ConnectSession.StartAsync(_db, ConnectApi.HeldCalls);
        var connection = await s.ConnectionAsync();
        var hold = new TaskCompletionSource();
        s.Erp.Faults.HoldCalls[2] = hold.Task;
        var request = s.StartRunAsync(connection);
        try
        {
            await s.WaitForErpCallAsync(2, request); // page 1 is committed
            await s.SetEnabledAsync(connection, false);
        }
        finally
        {
            hold.TrySetResult();
        }

        using var response = await request.WaitAsync(TestContext.Current.CancellationToken);
        var (run, _) = await ConnectApi.AssertRunCreatedAsync(response);
        Assert.Equal("failed", ConnectApi.Status(run));
        Assert.Equal(ConnectContract.DisabledSummary, run.GetProperty("errorSummary").GetString());
        Assert.Equal(5, ConnectApi.Counter(run, "read"));
        Assert.Equal(5, ConnectApi.Counter(run, "created"));
        Assert.Equal(2, s.Erp.CallCount);
        Assert.Equal(5, await s.Data.AccountCountAsync());
        Assert.Equal(AfterPage1, await s.Data.WatermarkAsync(connection));

        // Re-enabled: the next run completes from the watermark without duplicates.
        await s.SetEnabledAsync(connection, true);
        Assert.Equal("succeeded", ConnectApi.Status((await s.RunOkAsync(connection)).Run));
        Assert.Equal(s.Erp.Customers.Count, await s.Data.AccountCountAsync());
    }

    [Theory(Timeout = 120_000, DisplayName = "AT-M1-19 F8 a lock or statement timeout rolls the page back, keeps the watermark and ends the run failed")]
    [InlineData("00:00:01", "00:00:30")]
    [InlineData("00:00:30", "00:00:02")]
    public async Task DatabaseTimeoutFailsThePage(string lockTimeout, string statementTimeout)
    {
        await using var s = await ConnectSession.StartAsync(
            _db,
            (ConnectContract.Settings.Runtime + ":LockTimeout", lockTimeout),
            (ConnectContract.Settings.Runtime + ":StatementTimeout", statementTimeout));
        var connection = await s.ConnectionAsync();
        await s.RunOkAsync(connection);
        Assert.Equal(AfterAll, await s.Data.WatermarkAsync(connection));

        // One page with two changes: C0002 is applied first, then C0003 waits for the row lock held here.
        s.Erp.Change("C0002", "city", "Meknès", Alias.Connect.Adapters.Mock.MockErp.FixtureBase.AddHours(1));
        s.Erp.Change("C0003", "city", "Oujda", Alias.Connect.Adapters.Mock.MockErp.FixtureBase.AddHours(2));
        var applied = await s.Data.LinkedAccountAsync(connection, "C0002");
        var locked = await s.Data.LinkedAccountAsync(connection, "C0003");
        await using (var blocker = new Npgsql.NpgsqlConnection(_db.App()))
        {
            await blocker.OpenAsync(TestContext.Current.CancellationToken);
            await using var transaction = await blocker.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await using var command = new Npgsql.NpgsqlCommand("SELECT id FROM crm.accounts WHERE id = @id FOR UPDATE", blocker, transaction);
            command.Parameters.AddWithValue("id", locked);
            await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

            // Without a timeout the run would wait for as long as the lock is held.
            using var response = await s.StartRunAsync(connection).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

            var (run, _) = await ConnectApi.AssertRunCreatedAsync(response);
            Assert.Equal("failed", ConnectApi.Status(run));
            Assert.Equal(0, ConnectApi.Counter(run, "updated"));
            Assert.Equal("Rabat", await s.Data.AccountFieldAsync(applied, "city"));
            Assert.Equal(AfterAll, await s.Data.WatermarkAsync(connection));
        }

        var (recovered, _) = await s.RunOkAsync(connection);
        Assert.Equal("succeeded", ConnectApi.Status(recovered));
        Assert.Equal(2, ConnectApi.Counter(recovered, "updated"));
        Assert.Equal("Oujda", await s.Data.AccountFieldAsync(locked, "city"));
    }

    [Theory(Timeout = 120_000, DisplayName = "AT-M1-19 F8 a lock or statement timeout before the run row exists is 503 sync-unavailable with Retry-After, starts nothing and is not stored under the key")]
    [InlineData("00:00:01", "00:00:30")]
    [InlineData("00:00:30", "00:00:02")]
    public async Task DatabaseTimeoutBeforeTheRunRowIs503(string lockTimeout, string statementTimeout)
    {
        await using var s = await ConnectSession.StartAsync(
            _db,
            (ConnectContract.Settings.Runtime + ":LockTimeout", lockTimeout),
            (ConnectContract.Settings.Runtime + ":StatementTimeout", statementTimeout));
        var connection = await s.ConnectionAsync();
        var key = ConnectApi.NewKey();
        await using (var blocker = new Npgsql.NpgsqlConnection(_db.App()))
        {
            await blocker.OpenAsync(TestContext.Current.CancellationToken);
            await using var transaction = await blocker.BeginTransactionAsync(TestContext.Current.CancellationToken);

            // Readers of the connection pass; the insert of the run row waits on its foreign key check.
            await using var command = new Npgsql.NpgsqlCommand(
                "SELECT id FROM connect.connections WHERE id = @id FOR UPDATE", blocker, transaction);
            command.Parameters.AddWithValue("id", connection);
            Assert.Equal(connection, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

            await AssertRunInsertIsBlockedAsync(s.Company, connection);

            using var response = await s.StartRunAsync(connection, key).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

            using var problem = await Api.AssertProblemAsync(response, ConnectContract.Problems.Unavailable);
            Assert.True(response.Headers.RetryAfter?.Delta >= TimeSpan.FromSeconds(1), "503 without a Retry-After of at least 1 s");
        }

        Assert.Empty(await s.RunsAsync(connection));
        Assert.Equal(0, s.Erp.CallCount);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company));

        // The lock is gone: the same key starts the run.
        Assert.Equal("succeeded", ConnectApi.Status((await s.RunOkAsync(connection, key)).Run));
        Assert.Single(await s.RunsAsync(connection));
    }

    /// <summary>Precondition: the lock held by the test really blocks a new run row.</summary>
    private async Task AssertRunInsertIsBlockedAsync(Guid company, Guid connection)
    {
        var exception = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql.ExecAsync(
            _db.App(),
            """
            SET lock_timeout = '200ms';
            INSERT INTO connect.sync_runs (id, company_id, connection_id, object_type, status, started_at, lease_expires_at,
                records_read, records_created, records_updated, records_skipped, records_failed)
            VALUES (@id, @c, @n, 'customers', 'running', now(), now() + interval '1 minute', 0, 0, 0, 0, 0)
            """,
            ("id", Guid.CreateVersion7()),
            ("c", company),
            ("n", connection)));
        Assert.Equal(Npgsql.PostgresErrorCodes.LockNotAvailable, exception.SqlState);
    }

    private Task<long> CountAccountsAsync(Guid company) =>
        Sql.ScalarAsync<long>(_db.App(), "SELECT count(*) FROM crm.accounts WHERE company_id = @c", ("c", company));
}
