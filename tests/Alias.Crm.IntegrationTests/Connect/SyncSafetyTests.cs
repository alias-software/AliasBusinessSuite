using Alias.Connect.Adapters.Mock;
using Alias.Connect.Runtime;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// AT-M1-19 sync safety at runtime level (ADR-0007): one running run per connection, safe watermark advancement,
/// shared timestamps across page boundaries, field ownership, manual accounts, interrupted-run recovery with lease
/// fencing, separate links per connection, dead letters from the same run (T02 review F-6). Real PostgreSQL 18.
/// </summary>
public sealed class SyncSafetyTests
{
    private readonly PostgresFixture _db;

    public SyncSafetyTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 start while a run holds the lease returns already running with the active run id")]
    public async Task StartWhileARunHoldsTheLeaseReturnsAlreadyRunning()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        HoldLongerThanAnyWait(h);
        var release = new TaskCompletionSource();
        h.Erp.Faults.HoldCalls[1] = release.Task;

        var first = h.RunAsync(connection);
        var activeId = await WaitForRunningRunAsync(connection);
        var second = await h.RunAsync(connection);

        var busy = Assert.IsType<SyncRunAlreadyRunning>(second);
        Assert.Equal(activeId, busy.ActiveRunId);
        release.SetResult();
        var finished = Assert.IsType<SyncRunFinished>(await first).Run;
        Assert.Equal(activeId, finished.Id);
        Assert.Equal("succeeded", finished.Status);
        Assert.Equal(1, await Sql.ScalarAsync<long>(_db.App(), "SELECT count(*) FROM connect.sync_runs WHERE connection_id = @k", ("k", connection)));
    }

    [Fact(DisplayName = "AT-M1-19 concurrent starts on one connection yield one run and already running for the others")]
    public async Task ConcurrentStartsYieldOneRunAndAlreadyRunningForTheOthers()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        HoldLongerThanAnyWait(h);
        var release = new TaskCompletionSource();
        h.Erp.Faults.HoldCalls[1] = release.Task;

        var starts = Enumerable.Range(0, 8).Select(_ => Task.Run(() => h.RunAsync(connection))).ToList();
        var activeId = await WaitForRunningRunAsync(connection);
        // Every loser has returned before the winner is released.
        await WaitUntilAsync(() => starts.Count(s => s.IsCompleted) == 7);
        release.SetResult();
        var results = await Task.WhenAll(starts);

        var finished = Assert.Single(results.OfType<SyncRunFinished>());
        Assert.Equal(activeId, finished.Run.Id);
        Assert.Equal(7, results.OfType<SyncRunAlreadyRunning>().Count(r => r.ActiveRunId == activeId));
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.Equal(1, await Sql.ScalarAsync<long>(_db.App(), "SELECT count(*) FROM connect.sync_runs WHERE connection_id = @k", ("k", connection)));
    }

    [Fact(DisplayName = "AT-M1-19 watermark is not advanced when a page read fails")]
    public async Task WatermarkIsNotAdvancedWhenAPageReadFails()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Faults.UnavailableFromCall = 2;

        var failed = await h.RunToEndAsync(connection);

        Assert.Equal("failed", failed.Status);
        Assert.Equal(5, failed.RecordsCreated);
        Assert.Equal(5, await h.AccountCountAsync());
        // Page 1 = C0001..C0005 (C0005 at +5 min, shared with C0006/C0007 on the next page).
        Assert.Equal("2026-11-02T08:05:00.0000000+00:00|C0005", await h.WatermarkAsync(connection));

        h.Erp.Faults.UnavailableFromCall = null;
        var recovered = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", recovered.Status);
        Assert.Equal(h.Erp.Customers.Count - 5, recovered.RecordsCreated);
        Assert.Equal(1, recovered.RecordsSkipped);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.Equal(h.Erp.Customers.Count, await h.LinkCountAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a page that fails while being applied is rolled back as a whole and the watermark stays")]
    public async Task APageThatFailsWhileBeingAppliedIsRolledBackAsAWhole()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        // Audit call 8 = third record of page 2: C0006 and C0007 were already upserted and audited in that transaction.
        h.Audit.FailOnCall = 8;

        var failed = await h.RunToEndAsync(connection);

        Assert.Equal("failed", failed.Status);
        Assert.Equal(5, failed.RecordsCreated);
        Assert.Equal(5, failed.RecordsRead);
        Assert.Equal(5, await h.AccountCountAsync());
        Assert.Equal(5, await h.LinkCountAsync(connection));
        Assert.Equal(5, (await h.AuditEventsAsync()).Count);
        Assert.Equal("2026-11-02T08:05:00.0000000+00:00|C0005", await h.WatermarkAsync(connection));
        Assert.StartsWith("internal-error: ", failed.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("Simulated audit store failure", failed.ErrorSummary, StringComparison.Ordinal);
        Assert.Contains("Simulated audit store failure", h.Logs.AllText, StringComparison.Ordinal);

        h.Audit.FailOnCall = null;
        var recovered = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", recovered.Status);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.Equal(h.Erp.Customers.Count, (await h.AuditEventsAsync()).Count);
    }

    [Fact(DisplayName = "AT-M1-19 records sharing a timestamp across a page boundary are not lost")]
    public async Task RecordsSharingATimestampAcrossAPageBoundaryAreNotLost()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var t = MockErp.FixtureBase.AddDays(1);
        foreach (var id in new[] { "S0005", "S0001", "S0004", "S0002", "S0003" })
        {
            h.Erp.SetCustomer(MockCustomer.Create(id, t, "Client fictif " + id));
        }

        h.Options.PageSize = 2;

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", run.Status);
        Assert.Equal(h.Erp.Customers.Count, run.RecordsCreated);
        foreach (var id in new[] { "S0001", "S0002", "S0003", "S0004", "S0005" })
        {
            Assert.NotEqual(Guid.Empty, await h.LinkedAccountAsync(connection, id));
        }

        Assert.Equal("2026-11-03T08:00:00.0000000+00:00|S0005", await h.WatermarkAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a run failing inside a shared timestamp loses nothing on resume")]
    public async Task ARunFailingInsideASharedTimestampLosesNothingOnResume()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.PageSize = 2;
        // Page 3 = C0005, C0006 (both at +5 min); page 4 would start with C0007 at the same timestamp.
        h.Erp.Faults.UnavailableFromCall = 4;

        var failed = await h.RunToEndAsync(connection);
        Assert.Equal("failed", failed.Status);
        Assert.Equal("2026-11-02T08:05:00.0000000+00:00|C0006", await h.WatermarkAsync(connection));

        h.Erp.Faults.UnavailableFromCall = null;
        var resumed = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", resumed.Status);
        Assert.Equal(2, resumed.RecordsSkipped);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.NotEqual(Guid.Empty, await h.LinkedAccountAsync(connection, "C0007"));
    }

    [Fact(DisplayName = "AT-M1-19 alias owned field is not overwritten by sync")]
    public async Task AliasOwnedFieldIsNotOverwrittenBySync()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync("""{"fixture":"synthetic-customers-v1","fieldOwnership":{"email":"alias"}}""");
        await h.RunToEndAsync(connection);
        var account = await h.LinkedAccountAsync(connection, "C0004");
        Assert.Equal("client04@mock-erp.example", await h.AccountFieldAsync(account, "email"));

        // A user edits the ALIAS-owned email in CRM; the ERP then changes both email and an ERP-owned field.
        await Sql.ExecAsync(_db.App(), "UPDATE crm.accounts SET email = 'commercial@alias.example' WHERE id = @id", ("id", account));
        h.Erp.Change("C0004", MockErp.Fields.Email, "nouveau@mock-erp.example", MockErp.FixtureBase.AddHours(1));
        h.Erp.Change("C0004", MockErp.Fields.City, "Tétouan", MockErp.FixtureBase.AddHours(1));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal(1, run.RecordsUpdated);
        Assert.Equal("commercial@alias.example", await h.AccountFieldAsync(account, "email"));
        Assert.Equal("Tétouan", await h.AccountFieldAsync(account, "city"));
        var update = Assert.Single(await h.AuditEventsAsync(), e => e.Action == "crm.account.updated");
        Assert.False(update.Changes!.RootElement.TryGetProperty("email", out _));

        // A change to an ALIAS-owned field only is not an update at all.
        h.Erp.Change("C0004", MockErp.Fields.Email, "encore@mock-erp.example", MockErp.FixtureBase.AddHours(2));
        var unchanged = await h.RunToEndAsync(connection);
        Assert.Equal(0, unchanged.RecordsUpdated);
        Assert.Equal("commercial@alias.example", await h.AccountFieldAsync(account, "email"));
    }

    [Fact(DisplayName = "AT-M1-19 erp owned field edited locally is overwritten by the erp value and audited")]
    public async Task ErpOwnedFieldEditedLocallyIsOverwrittenByTheErpValueAndAudited()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        await h.RunToEndAsync(connection);
        var account = await h.LinkedAccountAsync(connection, "C0008");
        await Sql.ExecAsync(_db.App(), "UPDATE crm.accounts SET city = 'Saisie locale' WHERE id = @id", ("id", account));
        h.Erp.Change("C0008", MockErp.Fields.Phone, "+212 5 11 11 11 11", MockErp.FixtureBase.AddHours(1));

        await h.RunToEndAsync(connection);

        Assert.Equal("Rabat", await h.AccountFieldAsync(account, "city"));
        var update = Assert.Single(await h.AuditEventsAsync(), e => e.Action == "crm.account.updated");
        Assert.Equal("Saisie locale", update.Changes!.RootElement.GetProperty("city").GetProperty("before").GetString());
        Assert.Equal("Rabat", update.Changes.RootElement.GetProperty("city").GetProperty("after").GetString());
    }

    [Fact(DisplayName = "AT-M1-19 manual account is never overwritten unless explicitly linked")]
    public async Task ManualAccountIsNeverOverwrittenUnlessExplicitlyLinked()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        // A manual account that happens to use the code of fixture record C0001.
        var manual = await TestData.AccountAsync(_db.App(), h.CompanyId, "MOCK-0001");

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal("Client test", await h.AccountFieldAsync(manual, "name"));
        Assert.Equal("manual", await h.AccountFieldAsync(manual, "source"));
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("C0001", dead.ExternalId);
        Assert.Equal("conflict:code", dead.Reason);

        // An explicit link (an administrator's decision) makes the manual account a sync target.
        await Sql.ExecAsync(
            _db.App(),
            """
            INSERT INTO connect.external_links (id, company_id, connection_id, object_type, external_id, alias_object_id, created_at, updated_at)
            VALUES (@id, @company, @connection, 'customers', 'C0001', @account, now(), now())
            """,
            ("id", Guid.CreateVersion7()),
            ("company", h.CompanyId),
            ("connection", connection),
            ("account", manual));
        h.Erp.Change("C0001", MockErp.Fields.City, "Kénitra", MockErp.FixtureBase.AddHours(1));

        var linked = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", linked.Status);
        Assert.Equal(1, linked.RecordsUpdated);
        Assert.Equal("Client fictif 01 (synthétique)", await h.AccountFieldAsync(manual, "name"));
        Assert.Equal("Kénitra", await h.AccountFieldAsync(manual, "city"));
        Assert.Equal("manual", await h.AccountFieldAsync(manual, "source"));
    }

    [Fact(DisplayName = "AT-M1-19 killed run becomes interrupted and the next run completes without duplicates")]
    public async Task KilledRunBecomesInterruptedAndTheNextRunCompletesWithoutDuplicates()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        HoldLongerThanAnyWait(h);
        var stalled = new TaskCompletionSource();
        h.Erp.Faults.HoldCalls[2] = stalled.Task;

        // Run A commits page 1, then stalls on page 2 (a dead process: no lease renewal).
        var runA = h.RunAsync(connection);
        var idA = await WaitForRunningRunAsync(connection);
        await WaitUntilAsync(() => h.Erp.CallCount >= 2);
        Assert.Equal(5, await h.AccountCountAsync());

        // Before the lease expires the connection is busy...
        Assert.Equal(idA, Assert.IsType<SyncRunAlreadyRunning>(await h.RunAsync(connection)).ActiveRunId);

        // ...after it expires, the next start marks A interrupted and resumes from A's last committed watermark.
        h.Clock.Advance(h.Options.LeaseDuration + TimeSpan.FromSeconds(1));
        var runB = await h.RunToEndAsync(connection);

        Assert.Equal("succeeded", runB.Status);
        Assert.Equal(h.Erp.Customers.Count - 5, runB.RecordsCreated);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.Equal(h.Erp.Customers.Count, await h.LinkCountAsync(connection));
        Assert.Equal("interrupted", await Sql.ScalarAsync<string>(_db.App(), "SELECT status FROM connect.sync_runs WHERE id = @id", ("id", idA)));

        // The stale worker wakes up: its lease is gone, so it must not write anything (fencing).
        stalled.SetResult();
        var resultA = Assert.IsType<SyncRunFinished>(await runA).Run;
        Assert.Equal(idA, resultA.Id);
        Assert.Equal("interrupted", resultA.Status);
        Assert.Equal(5, resultA.RecordsCreated);
        Assert.Contains("lease", resultA.ErrorSummary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.Equal(h.Erp.Customers.Count, (await h.AuditEventsAsync()).Count);
    }

    [Fact(DisplayName = "AT-M1-19 two connections with the same external id create two separate links")]
    public async Task TwoConnectionsWithTheSameExternalIdCreateTwoSeparateLinks()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var test = await h.ConnectionAsync();
        var prod = await h.ConnectionAsync();
        // The same ERP data under two connections (e.g. test and production dossiers); codes must differ per company.
        await h.RunToEndAsync(test);
        foreach (var customer in h.Erp.Customers)
        {
            var fields = new Dictionary<string, string?>(customer.Fields, StringComparer.Ordinal);
            fields.Remove(MockErp.Fields.Code);
            fields.Add(MockErp.Fields.Code, null);
            h.Erp.SetCustomer(customer with { Fields = fields });
        }

        var second = await h.RunToEndAsync(prod);

        Assert.Equal("succeeded", second.Status);
        Assert.Equal(h.Erp.Customers.Count, second.RecordsCreated);
        Assert.Equal(h.Erp.Customers.Count, await h.LinkCountAsync(test));
        Assert.Equal(h.Erp.Customers.Count, await h.LinkCountAsync(prod));
        Assert.Equal(2 * h.Erp.Customers.Count, await h.AccountCountAsync());
        Assert.NotEqual(await h.LinkedAccountAsync(test, "C0001"), await h.LinkedAccountAsync(prod, "C0001"));
    }

    [Fact(DisplayName = "AT-M1-19 poison record goes to dead letters of the same run and connection and the watermark advances")]
    public async Task PoisonRecordGoesToDeadLettersOfTheSameRunAndConnection()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var other = await h.ConnectionAsync();
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0009", MockErp.Fields.Ice, "ICE-INVALIDE", MockErp.FixtureBase.AddMinutes(9));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal(h.Erp.Customers.Count - 1, run.RecordsCreated);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal(connection, dead.ConnectionId);
        Assert.Equal(run.Id, dead.SyncRunId);
        Assert.Equal(dead.RunConnectionId, dead.ConnectionId);
        Assert.NotEqual(other, dead.ConnectionId);
        Assert.Equal("C0009", dead.ExternalId);
        Assert.Equal("invalid:ice:format", dead.Reason);
        Assert.Contains("ICE-INVALIDE", dead.Payload, StringComparison.Ordinal);
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|C0012", await h.WatermarkAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a connection of another company or a disabled connection cannot be synced")]
    public async Task AConnectionOfAnotherCompanyOrADisabledConnectionCannotBeSynced()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var otherCompany = await TestData.CompanyAsync(_db.App());
        var foreign = await h.ConnectionAsync(companyId: otherCompany);
        var disabled = await h.ConnectionAsync(enabled: false);

        Assert.IsType<SyncConnectionNotFound>(await h.RunAsync(foreign));
        Assert.IsType<SyncConnectionNotFound>(await h.RunAsync(Guid.CreateVersion7()));
        Assert.IsType<SyncConnectionDisabled>(await h.RunAsync(disabled));
        Assert.IsType<SyncObjectTypeNotSupported>(await h.Runner().RunAsync(
            new SyncRunRequest(h.CompanyId, disabled, "invoices", null), TestContext.Current.CancellationToken));
        Assert.Equal(0, h.Erp.CallCount);
        Assert.Equal(0, await Sql.ScalarAsync<long>(
            _db.App(),
            "SELECT count(*) FROM connect.sync_runs WHERE connection_id IN (@a, @b)",
            ("a", foreign),
            ("b", disabled)));
    }

    private async Task<Guid> WaitForRunningRunAsync(Guid connectionId)
    {
        Guid? id = null;
        await WaitUntilAsync(async () =>
        {
            id = await Sql.ScalarAsync<Guid?>(
                _db.App(),
                "SELECT id FROM connect.sync_runs WHERE connection_id = @k AND status = 'running'",
                ("k", connectionId));
            return id is not null;
        });
        return id!.Value;
    }

    /// <summary>
    /// A held ERP call ends when its attempt times out (real time), after which the policy would retry an unheld call.
    /// The call timeout therefore must exceed every wait in these tests (30 s each, review L-1), and the lease must
    /// outlive a fully retried call (<see cref="ConnectRuntimeOptions.Validate"/>).
    /// </summary>
    private static void HoldLongerThanAnyWait(ConnectHarness h)
    {
        h.Options.CallTimeout = TimeSpan.FromMinutes(2);
        h.Options.LeaseDuration = TimeSpan.FromMinutes(7);
    }

    private static Task WaitUntilAsync(Func<bool> condition) => WaitUntilAsync(() => Task.FromResult(condition()));

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not reached within 30 s");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }
}
