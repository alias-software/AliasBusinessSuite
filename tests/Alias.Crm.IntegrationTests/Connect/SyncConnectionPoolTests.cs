using System.Net;
using System.Net.Http.Json;
using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Abstractions.Credentials;
using Alias.Connect.Abstractions.Profiles;
using Alias.Connect.Abstractions.Sources;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Sync runs and the connection pool (T06b, review CR-1 / SEC-1). A run started over HTTP uses two connections: the request's
/// transaction, open for the whole run, and the runner's own. The limits on simultaneous starts keep the rest of the
/// application supplied. Every host here has the smallest pool that two simultaneous starts allow, and a short pool timeout.
/// </summary>
public sealed class SyncConnectionPoolTests
{
    private const int PoolSize = 14;

    private static readonly TimeSpan Prompt = TimeSpan.FromSeconds(5);

    private readonly PostgresFixture _db;

    public SyncConnectionPoolTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(Timeout = 120_000, DisplayName = "AT-M1-19 a run started over HTTP needs two free pooled connections; with one, the start is 503 and starts nothing")]
    [InlineData(2, HttpStatusCode.Created)]
    [InlineData(1, HttpStatusCode.ServiceUnavailable)]
    public async Task ARunNeedsTwoConnections(int free, HttpStatusCode expected)
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        await using var host = Host(s, new MockErpAdapter(s.Erp));
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);
        await using var taken = new TakenConnections(host);
        await taken.TakeAsync(PoolSize - free);

        using var response = await s.StartRunAsync(connection, ConnectApi.NewKey(), client).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
        var runs = expected == HttpStatusCode.Created ? 1 : 0;
        Assert.Equal(runs, (await s.RunsAsync(connection)).Count);
        Assert.Equal(runs, (await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company)).Count);
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 more starts of one company than the pool has connections: the excess is 503 at once, and another company and ordinary endpoints still work")]
    public async Task OneCompanyCannotStarveTheOthers()
    {
        const int Excess = PoolSize + 6;
        await using var s = await ConnectSession.StartAsync(_db);
        await using var b = await ConnectSession.StartAsync(_db);
        await using var host = Host(s, new MockErpAdapter(s.Erp), poolTimeoutSeconds: 10);
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);
        using var clientB = host.NewClient();
        await clientB.StartSessionAsync(b.User);

        // One session per start, and all connections exist, before the first start: the starts below are really simultaneous.
        var held = await s.ConnectionAsync();
        var targets = new List<Guid>();
        for (var i = 0; i < Excess; i++)
        {
            // Every fourth id is unknown: such a start needs a second connection too.
            targets.Add(i % 4 == 3 ? Guid.CreateVersion7() : await s.ConnectionAsync());
        }

        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        for (var call = 1; call <= Excess + 1; call++)
        {
            s.Erp.Faults.HoldCalls[call] = hold.Task;
        }

        var copies = targets.Select(_ => Copy(host, client)).ToList();
        var all = new List<Task<HttpResponseMessage>>();
        try
        {
            var running = s.StartRunAsync(held, ConnectApi.NewKey(), client);
            all.Add(running);
            await s.WaitForErpCallAsync(1, running);
            var excess = targets.Zip(copies, (id, copy) => s.StartRunAsync(id, ConnectApi.NewKey(), copy)).ToList();
            all.AddRange(excess);
            await Task.WhenAny(Task.WhenAll(excess), Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken));

            // Without the limits the starts hold every connection here, and this request waits for the pool timeout (10 s).
            using (var list = await client.SendAsync(HttpMethod.Get, ConnectContract.Connections, company: s.Company).WaitAsync(Prompt, TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            }

            // Company B's credentials are not in this ERP: its run ends failed, but it starts, which is what the limits decide.
            var connectionB = await b.ConnectionAsync();
            for (var call = 2; call <= Excess + 1; call++)
            {
                s.Erp.Faults.HoldCalls.Remove(call);
            }

            using (var other = await b.StartRunAsync(connectionB, ConnectApi.NewKey(), clientB).WaitAsync(Prompt, TestContext.Current.CancellationToken))
            {
                await ConnectApi.AssertRunCreatedAsync(other);
            }

            foreach (var refused in await Task.WhenAll(excess).WaitAsync(Prompt, TestContext.Current.CancellationToken))
            {
                using var problem = await Api.AssertProblemAsync(refused, ConnectContract.Problems.Unavailable);
                Assert.True(refused.Headers.RetryAfter?.Delta >= TimeSpan.FromSeconds(1));
            }

            foreach (var id in targets)
            {
                Assert.Empty(await s.RunsAsync(id));
            }

            Assert.Equal(1L, await Sql.ScalarAsync<long>(
                _db.Admin(), "SELECT count(*) FROM connect.sync_runs WHERE company_id = @c", ("c", s.Company)));
            Assert.Equal(0L, await Sql.ScalarAsync<long>(
                _db.Admin(), "SELECT count(*) FROM core.idempotency_records WHERE company_id = @c", ("c", s.Company)));
        }
        finally
        {
            hold.TrySetResult();
            foreach (var response in await Task.WhenAll(all))
            {
                response.Dispose();
            }

            copies.ForEach(c => c.Dispose());
        }

        Assert.Equal("succeeded", Assert.Single(await s.RunsAsync(held)).Status);
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 the host limit refuses a company that has not reached its own, with the same answer")]
    public async Task TheHostLimitAppliesToEveryCompany()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        await using var b = await ConnectSession.StartAsync(_db);
        await using var c = await ConnectSession.StartAsync(_db);
        await using var host = Host(s, new MockErpAdapter(s.Erp));
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        s.Erp.Faults.HoldCalls[2] = hold.Task;
        using var clientA = host.NewClient();
        using var clientB = host.NewClient();
        using var clientC = host.NewClient();
        await clientA.StartSessionAsync(s.User);
        await clientB.StartSessionAsync(b.User);
        await clientC.StartSessionAsync(c.User);
        using var secondA = Copy(host, clientA);
        var connectionA = await s.ConnectionAsync();
        var connectionB = await b.ConnectionAsync();
        var connectionC = await c.ConnectionAsync();
        var runs = new List<Task<HttpResponseMessage>>();
        try
        {
            runs.Add(s.StartRunAsync(connectionA, client: clientA));
            await s.WaitForErpCallAsync(1, runs[0]);
            runs.Add(b.StartRunAsync(connectionB, client: clientB));
            await s.WaitForErpCallAsync(2, runs[1]);

            using var byHostLimit = await c.StartRunAsync(connectionC, client: clientC);
            using var byCompanyLimit = await s.StartRunAsync(connectionA, client: secondA);

            using var x = await Api.AssertProblemAsync(byHostLimit, ConnectContract.Problems.Unavailable);
            using var y = await Api.AssertProblemAsync(byCompanyLimit, ConnectContract.Problems.Unavailable);
            Assert.Equal(await ConnectApi.ComparableProblemAsync(byCompanyLimit), await ConnectApi.ComparableProblemAsync(byHostLimit));
            Assert.Equal(byCompanyLimit.Headers.RetryAfter, byHostLimit.Headers.RetryAfter);
        }
        finally
        {
            hold.TrySetResult();
            foreach (var response in await Task.WhenAll(runs).WaitAsync(TestContext.Current.CancellationToken))
            {
                response.Dispose();
            }
        }
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 a slot is free again after a success, a failed run, a refused start, an exception and a client disconnect")]
    public async Task SlotsAreReleased()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var failure = new SyncStartAuditTests.AuditFailure();
        await using var host = Host(s, new MockErpAdapter(s.Erp), services => SyncStartAuditTests.FailingAuditWriter.Replace(services, failure));
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);

        // One slot per company: a slot that is not released makes every later start 503.
        Assert.Equal(HttpStatusCode.Created, await StatusAsync(s.StartRunAsync(connection, client: client)));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(s.StartRunAsync(Guid.CreateVersion7(), client: client)));
        await s.SetEnabledAsync(connection, false);
        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(s.StartRunAsync(connection, client: client)));
        await s.SetEnabledAsync(connection, true);

        s.Erp.Faults.UnavailableFromCall = s.Erp.CallCount + 1;
        using (var failed = await s.StartRunAsync(connection, client: client))
        {
            Assert.Equal("failed", ConnectApi.Status((await ConnectApi.AssertRunCreatedAsync(failed)).Run));
        }

        s.Erp.Faults.UnavailableFromCall = null;

        failure.Exception = new InvalidOperationException("test");
        Assert.Equal(HttpStatusCode.InternalServerError, await StatusAsync(s.StartRunAsync(connection, client: client)));
        failure.Exception = null;

        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var next = s.Erp.CallCount + 1;
        s.Erp.Faults.HoldCalls[next] = hold.Task;
        using var browser = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var abandoned = AbandonableStartAsync(host, client, s.Company, connection, browser.Token);
        await s.WaitForErpCallAsync(next, abandoned);
        await browser.CancelAsync();
        hold.TrySetResult();

        // The in-memory server ends the client's call when the server has finished the request.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);

        Assert.Equal(HttpStatusCode.Created, await StatusAsync(s.StartRunAsync(connection, client: client)));
    }

    [Theory(Timeout = 120_000, DisplayName = "AT-M1-19 a run whose end cannot be recorded for lack of a connection is recorded by a later attempt, or answered 201 as still running")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheEndOfARunSurvivesAnEmptyPool(bool connectionsReturn)
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var adapter = new PoolDrainingAdapter(new MockErpAdapter(s.Erp));
        await using var host = Host(s, adapter);
        await using var taken = new TakenConnections(host);
        adapter.Drain = () => taken.TakeAsync(int.MaxValue);
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);

        var request = s.StartRunAsync(connection, client: client);
        if (connectionsReturn)
        {
            await WaitForFinishRetryAsync(s, request);
            await taken.ReturnAsync();
        }

        using var response = await request.WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var expected = connectionsReturn ? "succeeded" : "running";
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(expected, ConnectApi.Status(json.RootElement));
        var stored = Assert.Single(await s.RunsAsync(connection));
        Assert.Equal(expected, stored.Status);
        Assert.Equal(ConnectApi.Id(json.RootElement), stored.Id);
        if (!connectionsReturn)
        {
            // The lease is the last resort: until it expires, a new start names this run.
            await taken.ReturnAsync();
            using var next = await s.StartRunAsync(connection, client: client);
            Assert.Equal(stored.Id, await ConnectApi.AssertAlreadyRunningAsync(next));
        }
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 a run that loses the pool while a page is applied ends failed with a fixed text, and only the log has the detail")]
    public async Task AFailedPageOnAnEmptyPoolIsRecorded()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        await using var host = Host(s, new MockErpAdapter(s.Erp));
        await using var taken = new TakenConnections(host);
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Erp.Faults.HoldCalls[1] = hold.Task;

        var request = s.StartRunAsync(connection, client: client);
        try
        {
            await s.WaitForErpCallAsync(1, request);
            await taken.TakeAsync(int.MaxValue);
        }
        finally
        {
            hold.TrySetResult();
        }

        await WaitForFinishRetryAsync(s, request);
        await taken.ReturnAsync();
        using var response = await request.WaitAsync(TestContext.Current.CancellationToken);

        var (run, _) = await ConnectApi.AssertRunCreatedAsync(response);
        Assert.Equal("failed", ConnectApi.Status(run));
        const string Expected = "database-unavailable: The database did not answer in time. The next run continues from the watermark.";
        Assert.Equal(Expected, run.GetProperty("errorSummary").GetString());
        Assert.Equal(Expected, Assert.Single(await s.RunsAsync(connection)).ErrorSummary);
        Assert.Contains(s.Logs.Entries, e => e.Contains("ConnectRunFailed", StringComparison.Ordinal)
            && e.Contains("pool has been exhausted", StringComparison.Ordinal));
    }

    private static async Task WaitForFinishRetryAsync(ConnectSession s, Task request)
    {
        while (!s.Logs.AllText.Contains("ConnectRunFinishRetry", StringComparison.Ordinal))
        {
            Assert.False(request.IsCompleted, "the run ended without a failed attempt to record its end");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static ApiClient Copy(CrmHost host, ApiClient client)
    {
        var copy = host.NewClient();
        copy.ImportSession(client);
        return copy;
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> AbandonableStartAsync(
        CrmHost host, ApiClient client, Guid company, Guid connection, CancellationToken cancellationToken)
    {
        using var http = new HttpClient(host.Server.CreateHandler()) { BaseAddress = new Uri("https://localhost") };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ConnectContract.SyncRuns, UriKind.Relative));
        request.Content = JsonContent.Create(ConnectApi.Body(connection));
        request.Headers.Add("Cookie", string.Join("; ", client.Cookies.Select(c => c.Key + "=" + c.Value)));
        request.Headers.Add(AuthContract.CompanyHeader, company.ToString("D"));
        request.Headers.TryAddWithoutValidation(AuthContract.AntiforgeryHeader, client.AntiforgeryToken);
        return await http.SendAsync(request, cancellationToken);
    }

    /// <summary>Two simultaneous starts, one per company.</summary>
    private CrmHost Host(ConnectSession s, IErpAdapter adapter, Action<IServiceCollection>? more = null, int poolTimeoutSeconds = 2)
    {
        var app = new NpgsqlConnectionStringBuilder(_db.App())
        {
            Pooling = true,
            MaxPoolSize = PoolSize,
            Timeout = poolTimeoutSeconds
        };
        var settings = ConnectApi.HeldCalls.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        settings.Add("Connect:SyncRuns:MaxConcurrent", "2");
        settings.Add("Connect:SyncRuns:MaxConcurrentPerCompany", "1");
        return new CrmHost(
            app.ConnectionString,
            services =>
            {
                services.AddSingleton(adapter);
                services.AddSingleton<ILoggerProvider>(s.Logs);
                more?.Invoke(services);
            },
            settings);
    }

    /// <summary>Connections taken from the host's own pool.</summary>
    private sealed class TakenConnections : IAsyncDisposable
    {
        private readonly CrmHost _host;
        private readonly List<NpgsqlConnection> _connections = new();

        public TakenConnections(CrmHost host)
        {
            _host = host;
        }

        /// <summary>Takes this many connections, or all there are.</summary>
        public async Task TakeAsync(int count)
        {
            var source = _host.Services.GetRequiredService<NpgsqlDataSource>();
            try
            {
                while (_connections.Count < count)
                {
                    _connections.Add(await source.OpenConnectionAsync(TestContext.Current.CancellationToken));
                }
            }
            catch (NpgsqlException exception) when (exception.InnerException is TimeoutException)
            {
                // The pool is empty.
            }
        }

        public async Task ReturnAsync()
        {
            foreach (var connection in _connections)
            {
                await connection.DisposeAsync();
            }

            _connections.Clear();
        }

        public async ValueTask DisposeAsync() => await ReturnAsync();
    }

    /// <summary>An ERP without changes; its only call empties the pool, so the next thing the runner does finds no connection.</summary>
    private sealed class PoolDrainingAdapter : IErpAdapter, IErpCustomerSource
    {
        private readonly IErpAdapter _inner;

        public PoolDrainingAdapter(IErpAdapter inner)
        {
            _inner = inner;
        }

        public Func<Task>? Drain { get; set; }

        public string AdapterType => _inner.AdapterType;

        public bool SupportsProfile(string adapterProfile) => _inner.SupportsProfile(adapterProfile);

        public IReadOnlyList<FieldMapping> DefaultCustomerMapping(string adapterProfile) => _inner.DefaultCustomerMapping(adapterProfile);

        public IErpCustomerSource CreateCustomerSource(ErpConnectionProfile profile, ErpCredential credential) => this;

        public async Task<ErpPage<ErpCustomerRecord>> ReadChangesAsync(ErpPageRequest request, CancellationToken cancellationToken)
        {
            await Drain!();
            return new ErpPage<ErpCustomerRecord>(Array.Empty<ErpCustomerRecord>(), false);
        }
    }
}
