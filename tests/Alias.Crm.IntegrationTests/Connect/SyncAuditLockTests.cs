using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// A running sync holds no lock on <c>core.audit_events</c> in the request's transaction (T06b). If it did, a statement
/// waiting for the whole table would queue behind the request, the runner's audit rows would queue behind that statement, and
/// the request waits for the runner: a deadlock PostgreSQL cannot see, ended only by the lock timeout.
/// </summary>
public sealed class SyncAuditLockTests
{
    private readonly PostgresFixture _db;

    public SyncAuditLockTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-19 a run started over HTTP does not block a table lock on the audit log, and completes with its audit row")]
    public async Task RunDoesNotLockTheAuditLog()
    {
        await using var s = await ConnectSession.StartAsync(_db, ConnectApi.HeldCalls);
        var connection = await s.ConnectionAsync();
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        var request = s.StartRunAsync(connection, ConnectApi.NewKey());
        try
        {
            await s.WaitForErpCallAsync(1, request);

            // TRUNCATE takes the table lock first; the append-only trigger then refuses it, so no row is lost.
            await Sql.FailsWithAsync(Sql.AuditAppendOnly, () => Sql.ExecAsync(_db.Migrator(), "TRUNCATE core.audit_events"))
                .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        }
        finally
        {
            hold.TrySetResult();
        }

        using var response = await request.WaitAsync(TestContext.Current.CancellationToken);

        var (run, _) = await ConnectApi.AssertRunCreatedAsync(response);
        Assert.Equal("succeeded", ConnectApi.Status(run));
        var started = Assert.Single(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company));
        Assert.Equal(ConnectApi.Id(run).ToString("D"), started.ObjectId);
    }
}
