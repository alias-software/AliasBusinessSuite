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

    [Theory(Timeout = 180_000, DisplayName = "AT-M1-19 HTTP simultaneous runs of several companies on a small pool all answer, never mix companies, and a refused start leaves nothing")]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    public async Task SimultaneousRunsOnASmallPool(int poolSize)
    {
        await using var s = await T06bSession.StartAsync(_db);
        await using var host = PooledHost(s, poolSize);
        var role = await AuthData.RoleAsync(_db.App(), T06bContract.Permission);
        var starts = new List<(Guid Company, Guid Connection, ApiClient Client, string Key)>();
        for (var i = 0; i < 3; i++)
        {
            var company = await TestData.CompanyAsync(_db.App());
            var user = await AuthData.UserAsync(_db.App(), (company, role));
            for (var j = 0; j < 2; j++)
            {
                var client = host.NewClient();
                await client.StartSessionAsync(user);
                starts.Add((company, await s.ConnectionAsync(companyId: company), client, T06b.NewKey()));
            }
        }

        var responses = await Task.WhenAll(starts.Select(x => T06b.PostAsync(x.Client, x.Company, T06b.Body(x.Connection), x.Key)))
            .WaitAsync(TimeSpan.FromSeconds(90), TestContext.Current.CancellationToken);

        var stranded = new HashSet<Guid>();
        for (var i = 0; i < starts.Count; i++)
        {
            using var response = responses[i];
            var runs = await s.RunsAsync(starts[i].Connection);
            if (response.StatusCode == HttpStatusCode.Created)
            {
                Assert.NotEqual("running", Assert.Single(runs).Status);
            }
            else
            {
                // 503 when the run finds no free connection in time; 500 when the request itself finds none, or when a run
                // already started cannot even be finished (it then stays running until its lease expires).
                Assert.Contains(response.StatusCode, new[] { HttpStatusCode.ServiceUnavailable, HttpStatusCode.InternalServerError });
                Assert.True(
                    runs.Count == 0 || (response.StatusCode == HttpStatusCode.InternalServerError && runs.Count == 1 && runs[0].Status == "running"),
                    $"{(int)response.StatusCode} with runs: {string.Join(", ", runs)}");
                if (runs.Count == 1)
                {
                    stranded.Add(starts[i].Connection);
                }
            }
        }

        if (poolSize >= 2 * starts.Count)
        {
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        }

        foreach (var x in starts)
        {
            using var retry = await T06b.PostAsync(x.Client, x.Company, T06b.Body(x.Connection), x.Key);
            if (stranded.Contains(x.Connection))
            {
                Assert.Equal(Assert.Single(await s.RunsAsync(x.Connection)).Id, await T06b.AssertAlreadyRunningAsync(retry));
            }
            else
            {
                await T06b.AssertRunCreatedAsync(retry);
            }

            x.Client.Dispose();
        }

        foreach (var company in starts.Select(x => x.Company).Distinct())
        {
            Assert.InRange(await CountAsync("SELECT count(*) FROM crm.accounts WHERE company_id = @c", company), 0, s.Erp.Customers.Count);
            if (!starts.Any(x => x.Company == company && stranded.Contains(x.Connection)))
            {
                Assert.Equal(s.Erp.Customers.Count, await CountAsync("SELECT count(*) FROM crm.accounts WHERE company_id = @c", company));
            }

            Assert.Equal(0, await CountAsync(
                """
                SELECT count(*) FROM connect.external_links l JOIN crm.accounts a ON a.id = l.alias_object_id
                WHERE l.company_id = @c AND a.company_id <> l.company_id
                """,
                company));
            Assert.Equal(
                await CountAsync("SELECT count(*) FROM connect.sync_runs WHERE company_id = @c", company),
                (await T04Data.RowsAsync(_db.Admin(), T06bContract.StartedAction, companyId: company)).Count);
        }
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-11 HTTP when the idempotency record cannot be completed after a run, the key is free: a retry starts a second run that creates nothing")]
    public async Task LostCompletionFreesTheKey()
    {
        await using var s = await T06bSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var application = "t06b-" + Guid.NewGuid().ToString("N");
        await using var host = Host(s, new NpgsqlConnectionStringBuilder(_db.App()) { ApplicationName = application });
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);
        var key = T06b.NewKey();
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

        var (second, text) = await T06b.AssertRunCreatedAsync(retry);
        Assert.NotEqual(first.Id, T06b.Id(second));
        Assert.Equal("succeeded", T06b.Status(second));
        Assert.Equal(0, T06b.Counter(second, "created"));
        Assert.Equal(s.Erp.Customers.Count, await s.Data.AccountCountAsync());
        var started = await T04Data.RowsAsync(_db.Admin(), T06bContract.StartedAction, companyId: s.Company);
        Assert.Equal(
            new[] { first.Id, T06b.Id(second) }.Select(id => id.ToString("D")).Order(StringComparer.Ordinal),
            started.Select(r => r.ObjectId!).Order(StringComparer.Ordinal));

        // The second run was stored: from here the key replays it.
        using var replay = await s.StartRunAsync(connection, key, client);
        Assert.Equal(text, (await T06b.AssertRunCreatedAsync(replay)).Text);
        Assert.Equal(2, (await s.RunsAsync(connection)).Count);
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 HTTP a run in progress in another company never appears: its connection is the plain 404 and an own start is not blocked")]
    public async Task ActiveRunOfAnotherCompanyIsInvisible()
    {
        await using var a = await T06bSession.StartAsync(_db);
        await using var b = await T06bSession.StartAsync(_db, T06b.HeldCalls);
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
            using var foreignRun = await T06b.GetRunAsync(a.Client, a.Company, activeRun.Id);

            using var problem = await Api.AssertProblemAsync(foreign, T03Contract.Problems.NotFound);
            Assert.False(problem.RootElement.TryGetProperty("activeRunId", out _));
            Assert.DoesNotContain(activeRun.Id.ToString("D"), problem.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(await T06b.ComparableProblemAsync(unknown), await T06b.ComparableProblemAsync(foreign));
            using var notFound = await Api.AssertProblemAsync(foreignRun, T03Contract.Problems.NotFound);
            Assert.Equal("succeeded", T06b.Status((await a.RunOkAsync(await a.ConnectionAsync())).Run));
        }
        finally
        {
            hold.TrySetResult();
        }

        using var response = await running.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal("succeeded", T06b.Status((await T06b.AssertRunCreatedAsync(response)).Run));
    }

    private CrmHost PooledHost(T06bSession s, int poolSize) =>
        Host(s, new NpgsqlConnectionStringBuilder(_db.App()) { Pooling = true, MaxPoolSize = poolSize, Timeout = 3 });

    private static CrmHost Host(T06bSession s, NpgsqlConnectionStringBuilder app) =>
        new(app.ConnectionString, services => services.AddSingleton<IErpAdapter>(new MockErpAdapter(s.Erp)));

    private Task<long> CountAsync(string sql, Guid company) => Sql.ScalarAsync<long>(_db.App(), sql, ("c", company));
}
