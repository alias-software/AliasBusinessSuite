using System.Globalization;
using System.Net;
using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// QA verification of T06b (AT-M1-19 over HTTP): simultaneous runs of several companies on a small connection pool, a key
/// whose record could not be completed, and <c>activeRunId</c> across companies. Real host, mock ERP, PostgreSQL 18.
/// </summary>
public sealed class SyncHttpResilienceTests
{
    private readonly PostgresFixture _db;

    public SyncHttpResilienceTests(PostgresFixture db)
    {
        _db = db;
    }

    /// <summary>
    /// Six simultaneous starts: two for each of three companies. <paramref name="free"/> is what is left of the host's pool
    /// (2 x <paramref name="perHost"/> + 10 connections) for them: enough for all, or too little although the limits allow them.
    /// </summary>
    [Theory(Timeout = 180_000, DisplayName = "AT-M1-19 HTTP simultaneous runs of several companies all answer with little of the pool left, never mix companies, and a refused start leaves nothing")]
    [InlineData(6, 2, 22)]
    [InlineData(6, 2, 6)]
    [InlineData(6, 2, 3)]
    [InlineData(2, 1, 14)]
    public async Task SimultaneousRunsOnASmallPool(int perHost, int perCompany, int free)
    {
        await using var s = await ConnectSession.StartAsync(_db);
        await using var host = PooledHost(s, perHost, perCompany);
        var role = await AuthData.RoleAsync(_db.App(), ConnectContract.Permission);
        var starts = new List<(Guid Company, Guid Connection, ApiClient Client, string Key)>();
        for (var i = 0; i < 3; i++)
        {
            var company = await TestData.CompanyAsync(_db.App());
            var user = await AuthData.UserAsync(_db.App(), (company, role));
            for (var j = 0; j < 2; j++)
            {
                var client = host.NewClient();
                await client.StartSessionAsync(user);
                starts.Add((company, await s.ConnectionAsync(companyId: company), client, ConnectApi.NewKey()));
            }
        }

        var taken = await TakeAsync(host, (2 * perHost) + 10 - free);
        var responses = await Task.WhenAll(starts.Select(x => ConnectApi.PostAsync(x.Client, x.Company, ConnectApi.Body(x.Connection), x.Key)))
            .WaitAsync(TimeSpan.FromSeconds(90), TestContext.Current.CancellationToken);
        await ReturnAsync(taken);

        var enough = free >= 2 * starts.Count && perHost >= starts.Count;
        var unfinished = new Dictionary<Guid, Guid>();
        for (var i = 0; i < starts.Count; i++)
        {
            using var response = responses[i];
            var runs = await s.RunsAsync(starts[i].Connection);
            if (response.StatusCode == HttpStatusCode.Created)
            {
                var run = Assert.Single(runs);
                if (run.Status == "running")
                {
                    // Its end could not be recorded for lack of a connection.
                    unfinished.Add(starts[i].Connection, run.Id);
                }

                continue;
            }

            // 503: no slot, or no connection for the run. 500: no connection for the request itself.
            Assert.False(enough, $"{(int)response.StatusCode} although every start has a slot and its connections");
            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.ServiceUnavailable, HttpStatusCode.InternalServerError });
            Assert.Empty(runs);
        }

        Assert.True(!enough || unfinished.Count == 0, "a run was left running although connections were free");
        foreach (var x in starts)
        {
            using var retry = await ConnectApi.PostAsync(x.Client, x.Company, ConnectApi.Body(x.Connection), x.Key);
            Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
            var run = Assert.Single(await s.RunsAsync(x.Connection));
            Assert.Equal(unfinished.TryGetValue(x.Connection, out var id) ? id : run.Id, run.Id);
            x.Client.Dispose();
        }

        foreach (var company in starts.Select(x => x.Company).Distinct())
        {
            var accounts = await CountAsync("SELECT count(*) FROM crm.accounts WHERE company_id = @c", company);
            Assert.InRange(accounts, 0, s.Erp.Customers.Count);
            Assert.True(!enough || accounts == s.Erp.Customers.Count, $"{accounts} accounts");
            Assert.Equal(0, await CountAsync(
                """
                SELECT count(*) FROM connect.external_links l JOIN crm.accounts a ON a.id = l.alias_object_id
                WHERE l.company_id = @c AND a.company_id <> l.company_id
                """,
                company));
            Assert.Equal(
                await CountAsync("SELECT count(*) FROM connect.sync_runs WHERE company_id = @c", company),
                (await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: company)).Count);
        }
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 HTTP a failed page whose end cannot be recorded either is 201 running without a reason, and the start after the lease recovers it")]
    public async Task FailedPageAndLostEndIsStillRunning()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        await using var host = PooledHost(s, 2, 1);
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);
        var key = ConnectApi.NewKey();
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        var request = s.StartRunAsync(connection, key, client);
        List<NpgsqlConnection> taken;
        try
        {
            await s.WaitForErpCallAsync(1, request);
            taken = await TakeAsync(host, 13); // all but the request's own
        }
        finally
        {
            hold.TrySetResult();
        }

        using var response = await request.WaitAsync(TestContext.Current.CancellationToken);
        await ReturnAsync(taken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("running", ConnectApi.Status(json.RootElement));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, json.RootElement.GetProperty("errorSummary").ValueKind);
        var stranded = Assert.Single(await s.RunsAsync(connection));
        Assert.Equal("running", stranded.Status);
        Assert.Equal(0, await s.Data.AccountCountAsync());

        using (var blocked = await s.StartRunAsync(connection, client: client))
        {
            Assert.Equal(stranded.Id, await ConnectApi.AssertAlreadyRunningAsync(blocked));
        }

        // The lease expires: the next start marks the run interrupted and completes.
        await Sql.ExecAsync(
            _db.App(), "UPDATE connect.sync_runs SET lease_expires_at = now() - interval '1 second' WHERE id = @id", ("id", stranded.Id));
        using var next = await s.StartRunAsync(connection, client: client);
        Assert.Equal("succeeded", ConnectApi.Status((await ConnectApi.AssertRunCreatedAsync(next)).Run));
        Assert.Equal("interrupted", (await s.RunsAsync(connection)).Single(r => r.Id == stranded.Id).Status);
        Assert.Equal(s.Erp.Customers.Count, await s.Data.AccountCountAsync());
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 HTTP many refused, invalid and failing starts lose no slot: afterwards every slot can be used at the same time")]
    public async Task FailingStartsLoseNoSlot()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var disabled = await s.ConnectionAsync(enabled: false);
        var failing = await s.ConnectionAsync();
        var companyB = await TestData.CompanyAsync(_db.App());
        var userB = await AuthData.UserAsync(_db.App(), (companyB, await AuthData.RoleAsync(_db.App(), ConnectContract.Permission)));
        var failure = new SyncStartAuditTests.AuditFailure { Exception = new InvalidOperationException("test") };
        await using var host = PooledHost(s, 2, 1, services => SyncStartAuditTests.FailingAuditWriter.Replace(services, failure));
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);
        using var clientB = host.NewClient();
        await clientB.StartSessionAsync(userB);

        // One after another, so that each one really takes the company's only slot: a lost slot turns the next into a 503.
        for (var round = 0; round < 10; round++)
        {
            Assert.Equal(HttpStatusCode.InternalServerError, await StatusAsync(ConnectApi.Body(failing)));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(ConnectApi.Body(Guid.CreateVersion7())));
            Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(ConnectApi.Body(disabled)));
            Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(ConnectApi.Body(failing, "suppliers")));
            Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(ConnectApi.Body(failing), new string('k', 201)));
        }

        // At once: some fail in the slot, the others are refused without one.
        var copies = Enumerable.Range(0, 30).Select(_ => Copy(host, client)).ToList();
        var burst = await Task.WhenAll(copies.Select(c => ConnectApi.PostAsync(c, s.Company, ConnectApi.Body(failing))))
            .WaitAsync(TestContext.Current.CancellationToken);
        Assert.All(burst, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable }));
        Assert.Contains(burst, r => r.StatusCode == HttpStatusCode.InternalServerError);
        Array.ForEach(burst, r => r.Dispose());
        copies.ForEach(c => c.Dispose());
        Assert.Empty(await s.RunsAsync(failing));
        Assert.Equal(0, s.Erp.CallCount);

        failure.Exception = null;
        var connectionB = await s.ConnectionAsync(companyId: companyB);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        s.Erp.Faults.HoldCalls[2] = hold.Task;
        var first = ConnectApi.PostAsync(client, s.Company, ConnectApi.Body(failing));
        var second = Task.FromResult(new HttpResponseMessage());
        try
        {
            await s.WaitForErpCallAsync(1, first);
            second = ConnectApi.PostAsync(clientB, companyB, ConnectApi.Body(connectionB));
            await s.WaitForErpCallAsync(2, second);
        }
        finally
        {
            hold.TrySetResult();
        }

        using var a = await first;
        using var b = await second;
        Assert.Equal("succeeded", ConnectApi.Status((await ConnectApi.AssertRunCreatedAsync(a)).Run));
        Assert.Equal("succeeded", ConnectApi.Status((await ConnectApi.AssertRunCreatedAsync(b)).Run));

        async Task<HttpStatusCode> StatusAsync(object body, string? key = null)
        {
            using var response = await ConnectApi.PostAsync(client, s.Company, body, key);
            return response.StatusCode;
        }
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-11 HTTP when the idempotency record cannot be completed after a run, the key is free: a retry starts a second run that creates nothing")]
    public async Task LostCompletionFreesTheKey()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var application = "t06b-" + Guid.NewGuid().ToString("N");
        await using var host = Host(s, new NpgsqlConnectionStringBuilder(_db.App()) { ApplicationName = application });
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);
        var key = ConnectApi.NewKey();
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        var request = s.StartRunAsync(connection, key, client);
        try
        {
            await s.WaitForErpCallAsync(1, request);

            // The request's transaction is the only one open while the ERP call is held. Losing its connection loses the claim.
            Assert.Equal(1L, await Sql.ScalarAsync<long>(
                _db.Admin(),
                """
                SELECT count(*) FILTER (WHERE pg_terminate_backend(pid)) FROM pg_stat_activity
                WHERE application_name = @n AND state = 'idle in transaction'
                """,
                ("n", application)));
        }
        finally
        {
            hold.TrySetResult();
        }

        using var lost = await request.WaitAsync(TestContext.Current.CancellationToken);
        using var problem = await Api.AssertProblemAsync(lost, HttpStatusCode.InternalServerError);
        var first = Assert.Single(await s.RunsAsync(connection));
        Assert.Equal("succeeded", first.Status);
        Assert.Equal(s.Erp.Customers.Count, first.Created);

        using var retry = await s.StartRunAsync(connection, key, client);

        var (second, text) = await ConnectApi.AssertRunCreatedAsync(retry);
        Assert.NotEqual(first.Id, ConnectApi.Id(second));
        Assert.Equal("succeeded", ConnectApi.Status(second));
        Assert.Equal(0, ConnectApi.Counter(second, "created"));
        Assert.Equal(s.Erp.Customers.Count, await s.Data.AccountCountAsync());
        var started = await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company);
        Assert.Equal(
            new[] { first.Id, ConnectApi.Id(second) }.Select(id => id.ToString("D")).Order(StringComparer.Ordinal),
            started.Select(r => r.ObjectId!).Order(StringComparer.Ordinal));

        // The second run was stored: from here the key replays it.
        using var replay = await s.StartRunAsync(connection, key, client);
        Assert.Equal(text, (await ConnectApi.AssertRunCreatedAsync(replay)).Text);
        Assert.Equal(2, (await s.RunsAsync(connection)).Count);
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 HTTP a run in progress in another company never appears: its connection is the plain 404 and an own start is not blocked")]
    public async Task ActiveRunOfAnotherCompanyIsInvisible()
    {
        await using var a = await ConnectSession.StartAsync(_db);
        await using var b = await ConnectSession.StartAsync(_db, ConnectApi.HeldCalls);
        var connectionB = await b.ConnectionAsync();
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        b.Erp.Faults.HoldCalls[1] = hold.Task;
        var running = b.StartRunAsync(connectionB);
        try
        {
            await b.WaitForErpCallAsync(1, running);
            var activeRun = Assert.Single(await b.RunsAsync(connectionB));
            Assert.Equal("running", activeRun.Status);

            using var foreign = await a.StartRunAsync(connectionB);
            using var unknown = await a.StartRunAsync(Guid.CreateVersion7());
            using var foreignRun = await ConnectApi.GetRunAsync(a.Client, a.Company, activeRun.Id);

            using var problem = await Api.AssertProblemAsync(foreign, AuthContract.Problems.NotFound);
            Assert.False(problem.RootElement.TryGetProperty("activeRunId", out _));
            Assert.DoesNotContain(activeRun.Id.ToString("D"), problem.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(await ConnectApi.ComparableProblemAsync(unknown), await ConnectApi.ComparableProblemAsync(foreign));
            using var notFound = await Api.AssertProblemAsync(foreignRun, AuthContract.Problems.NotFound);
            Assert.Equal("succeeded", ConnectApi.Status((await a.RunOkAsync(await a.ConnectionAsync())).Run));
        }
        finally
        {
            hold.TrySetResult();
        }

        using var response = await running.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal("succeeded", ConnectApi.Status((await ConnectApi.AssertRunCreatedAsync(response)).Run));
    }

    /// <summary>A host with the smallest pool its limits allow, and a pool timeout of 3 s.</summary>
    private CrmHost PooledHost(ConnectSession s, int perHost, int perCompany, Action<IServiceCollection>? more = null)
    {
        var settings = ConnectApi.HeldCalls.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        settings.Add("Connect:SyncRuns:MaxConcurrent", perHost.ToString(CultureInfo.InvariantCulture));
        settings.Add("Connect:SyncRuns:MaxConcurrentPerCompany", perCompany.ToString(CultureInfo.InvariantCulture));
        var app = new NpgsqlConnectionStringBuilder(_db.App()) { Pooling = true, MaxPoolSize = (2 * perHost) + 10, Timeout = 3 };
        return Host(s, app, settings, more);
    }

    private static CrmHost Host(
        ConnectSession s, NpgsqlConnectionStringBuilder app, Dictionary<string, string>? settings = null, Action<IServiceCollection>? more = null) =>
        new(
            app.ConnectionString,
            services =>
            {
                services.AddSingleton<IErpAdapter>(new MockErpAdapter(s.Erp));
                more?.Invoke(services);
            },
            settings);

    private static ApiClient Copy(CrmHost host, ApiClient client)
    {
        var copy = host.NewClient();
        copy.ImportSession(client);
        return copy;
    }

    /// <summary>Takes connections from the host's own pool.</summary>
    private static async Task<List<NpgsqlConnection>> TakeAsync(CrmHost host, int count)
    {
        var source = host.Services.GetRequiredService<NpgsqlDataSource>();
        var taken = new List<NpgsqlConnection>();
        while (taken.Count < count)
        {
            taken.Add(await source.OpenConnectionAsync(TestContext.Current.CancellationToken));
        }

        return taken;
    }

    private static async Task ReturnAsync(List<NpgsqlConnection> taken)
    {
        foreach (var connection in taken)
        {
            await connection.DisposeAsync();
        }
    }

    private Task<long> CountAsync(string sql, Guid company) => Sql.ScalarAsync<long>(_db.App(), sql, ("c", company));
}
