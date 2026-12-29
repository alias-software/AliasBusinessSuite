using System.Data.Common;
using System.Net;
using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Adapters.Mock;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>The run row and the user's <c>connect.sync_run.started</c> row commit together, before any ERP call (T06b).</summary>
public sealed class SyncStartAuditTests
{
    private readonly PostgresFixture _db;

    public SyncStartAuditTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(Timeout = 120_000, DisplayName = "AT-M1-11 HTTP a start whose audit row fails leaves no run and calls no ERP, and the same key can start one later")]
    [InlineData(false, HttpStatusCode.InternalServerError)]
    [InlineData(true, HttpStatusCode.ServiceUnavailable)]
    public async Task FailedAuditRowStartsNothing(bool timeout, HttpStatusCode expected)
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        var failure = new AuditFailure { Exception = timeout ? new TimeoutException("test") : new InvalidOperationException("test") };
        await using var host = new CrmHost(_db.App(), services =>
        {
            services.AddSingleton<IErpAdapter>(new MockErpAdapter(s.Erp));
            FailingAuditWriter.Replace(services, failure);
        });
        using var client = host.NewClient();
        await client.StartSessionAsync(s.User);
        var key = ConnectApi.NewKey();

        using var refused = await s.StartRunAsync(connection, key, client).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, refused.StatusCode);
        Assert.Equal(1, failure.Hits);
        Assert.Empty(await s.RunsAsync(connection));
        Assert.Equal(0, s.Erp.CallCount);
        Assert.Empty(await StartedRowsAsync(s));

        failure.Exception = null;
        using var accepted = await s.StartRunAsync(connection, key, client);
        var (run, _) = await ConnectApi.AssertRunCreatedAsync(accepted);
        Assert.Equal("succeeded", ConnectApi.Status(run));
        Assert.Equal(ConnectApi.Id(run).ToString("D"), Assert.Single(await StartedRowsAsync(s)).ObjectId);
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-11 HTTP the start row is committed before the first ERP call, and a run interrupted later keeps it with its user")]
    public async Task InterruptedRunKeepsItsStartRow()
    {
        await using var s = await ConnectSession.StartAsync(
            _db, ConnectApi.HeldCalls.Append((ConnectContract.Settings.MaxDuration, "00:00:06")).ToArray());
        var connection = await s.ConnectionAsync();
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        try
        {
            var request = s.StartRunAsync(connection, ConnectApi.NewKey());
            await s.WaitForErpCallAsync(1, request);

            // Visible to others while the run is still going: a host crash from here on cannot lose it.
            var during = Assert.Single(await StartedRowsAsync(s));
            Assert.Equal("running", Assert.Single(await s.RunsAsync(connection)).Status);

            using var response = await request.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

            var (run, _) = await ConnectApi.AssertRunCreatedAsync(response);
            Assert.Equal("interrupted", ConnectApi.Status(run));
            Assert.StartsWith("Stopped at the maximum duration", run.GetProperty("errorSummary").GetString(), StringComparison.Ordinal);
            var after = Assert.Single(await StartedRowsAsync(s));
            Assert.Equal(during, after);
            Assert.Equal(ConnectApi.Id(run).ToString("D"), after.ObjectId);
            Assert.Equal(s.User.Id, after.ActorId);
            Assert.Equal(s.User.UserName, after.ActorDisplay);
        }
        finally
        {
            hold.TrySetResult();
        }
    }

    private async Task<List<Audit.AuditRow>> StartedRowsAsync(ConnectSession s) =>
        (await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company)).ToList();

    internal sealed class AuditFailure
    {
        public Exception? Exception { get; set; }

        public int Hits { get; set; }
    }

    /// <summary>Inserts the start row, then fails: the insert must be rolled back together with the run row.</summary>
    internal sealed class FailingAuditWriter : IAuditWriter
    {
        private readonly IAuditWriter _inner;
        private readonly AuditFailure _failure;

        public FailingAuditWriter(IAuditWriter inner, AuditFailure failure)
        {
            _inner = inner;
            _failure = failure;
        }

        public static void Replace(IServiceCollection services, AuditFailure failure)
        {
            var writer = services.Last(d => d.ServiceType == typeof(IAuditWriter)).ImplementationType!;
            services.AddScoped<IAuditWriter>(sp => new FailingAuditWriter((IAuditWriter)ActivatorUtilities.CreateInstance(sp, writer), failure));
        }

        public async Task AppendAsync(AuditEntry entry, DbTransaction transaction, CancellationToken cancellationToken)
        {
            await _inner.AppendAsync(entry, transaction, cancellationToken);
            if (entry.Action == ConnectContract.StartedAction && _failure.Exception is { } exception)
            {
                _failure.Hits++;
                throw exception;
            }
        }

        public Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken) => _inner.AppendAsync(entry, cancellationToken);

        public Task AppendDenialAsync(AuditEntry entry) => _inner.AppendDenialAsync(entry);

        public Task AppendDenialAsync(AuditEntry entry, string floodSubject) => _inner.AppendDenialAsync(entry, floodSubject);
    }
}
