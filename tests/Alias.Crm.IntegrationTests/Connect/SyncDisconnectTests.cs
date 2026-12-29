using System.Text.Json;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// A client that disconnects during a run (T06b): the run, its start audit row and its idempotency record all complete. The
/// in-memory server ends the client's call only when the server has finished, so the held ERP call is released before the
/// client's call is awaited.
/// </summary>
public sealed class SyncDisconnectTests
{
    private readonly PostgresFixture _db;

    public SyncDisconnectTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-11 HTTP a run whose client is gone completes with its audit row and its record, and a retry replays it")]
    public async Task RunCompletesWithoutItsClient()
    {
        await using var s = await ConnectSession.StartAsync(_db, ConnectApi.HeldCalls);
        var connection = await s.ConnectionAsync();
        var key = ConnectApi.NewKey();
        var body = JsonSerializer.Serialize(ConnectApi.Body(connection));
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Erp.Faults.HoldCalls[1] = hold.Task;
        using var browser = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var request = ConnectApi.PostRawAsync(s, body, key, browser.Token);
        try
        {
            await s.WaitForErpCallAsync(1, request);
            await browser.CancelAsync();
        }
        finally
        {
            hold.TrySetResult();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);

        // The client's call ends with the server's: the outcome is committed.
        var run = Assert.Single(await s.RunsAsync(connection));
        Assert.Equal("succeeded", run.Status);
        Assert.Equal(s.Erp.Customers.Count, run.Created);
        var started = Assert.Single(await AuditData.RowsAsync(_db.Admin(), ConnectContract.StartedAction, companyId: s.Company));
        Assert.Equal(run.Id.ToString("D"), started.ObjectId);
        var calls = s.Erp.CallCount;

        using var retry = await ConnectApi.PostRawAsync(s, body, key, TestContext.Current.CancellationToken);

        var (replayed, _) = await ConnectApi.AssertRunCreatedAsync(retry);
        Assert.Equal(run.Id, ConnectApi.Id(replayed));
        Assert.Equal(calls, s.Erp.CallCount);
        Assert.Single(await s.RunsAsync(connection));
    }
}
