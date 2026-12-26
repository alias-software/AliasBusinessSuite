using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Pool sizing of a run started over HTTP (T06b): the request's transaction stays open for the whole run, so a run needs two
/// pooled connections. With too few, the wait is bounded by the pool's own timeout: it ends in a refusal, never a deadlock.
/// </summary>
public sealed class SyncConnectionPoolTests
{
    private readonly PostgresFixture _db;

    public SyncConnectionPoolTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 a run started over HTTP needs two pooled connections and no more")]
    public async Task TwoConnectionsAreEnough()
    {
        await using var s = await T06bSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        await using var host = Host(s, poolSize: 2);
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);

        using var response = await s.StartRunAsync(connection, T06b.NewKey(), client).WaitAsync(TestContext.Current.CancellationToken);

        var (run, _) = await T06b.AssertRunCreatedAsync(response);
        Assert.Equal("succeeded", T06b.Status(run));
        Assert.Equal(s.Erp.Customers.Count, T06b.Counter(run, "created"));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 without a free pooled connection a start is 503 after the pool timeout, starts nothing and does not deadlock")]
    public async Task ExhaustedPoolIsUnavailable()
    {
        await using var s = await T06bSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        await using var host = Host(s, poolSize: 1);
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);

        using var response = await s.StartRunAsync(connection, T06b.NewKey(), client)
            .WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        using var problem = await Api.AssertProblemAsync(response, T06bContract.Problems.Unavailable);
        Assert.Empty(await s.RunsAsync(connection));
        Assert.Equal(0, s.Erp.CallCount);
        Assert.Empty(await T04Data.RowsAsync(_db.Admin(), T06bContract.StartedAction, companyId: s.Company));
    }

    private CrmHost Host(T06bSession s, int poolSize)
    {
        var app = new NpgsqlConnectionStringBuilder(_db.App())
        {
            Pooling = true,
            MaxPoolSize = poolSize,
            Timeout = 3
        };
        return new CrmHost(app.ConnectionString, services => services.AddSingleton<IErpAdapter>(new MockErpAdapter(s.Erp)));
    }
}
