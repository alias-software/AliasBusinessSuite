using System.Data.Common;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// T05 code review M-1: once an idempotent handler has succeeded, a client that disconnects no longer undoes it. The write
/// and its record commit, and a retry replays the whole response. Real host, PostgreSQL 18.
/// </summary>
public sealed class AccountDisconnectTests
{
    private readonly PostgresFixture _db;

    public AccountDisconnectTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-20 T05 M-1 a client that disconnects while the handler runs: the account commits once and a retry replays the full response")]
    public async Task DisconnectDuringTheHandlerStillCommits()
    {
        var gate = new DisconnectGate(handlerObservesToken: false);
        await using var s = await AccountsApi.SalesRepAsync(_db, gate.Install);
        var session = s.Client.ExportSession();
        var body = AccountsApi.Body().With("city", "Rabat");
        var key = AccountsApi.NewKey();

        await DisconnectAsync(s, gate, body, key, TestContext.Current.CancellationToken);

        var record = Assert.Single(await AccountsApi.IdempotencyRowsAsync(_db.Admin(), key));
        Assert.Equal(201, record.Status);
        var account = Assert.Single(await AccountsApi.AccountsInAsync(_db.App(), s.Company));

        using var retryClient = s.Host.NewClient();
        retryClient.ImportSession(session);
        using var retry = await AccountsApi.CreateAsync(retryClient, s.Company, body, key);

        var created = await AccountsApi.AssertCreatedAsync(retry);
        using var json = created.Body;
        Assert.Equal(record.Body, created.Text);
        Assert.Equal(account.Id, created.Id);
        Assert.Equal("Rabat", json.RootElement.GetProperty("city").GetString());
        Assert.Equal(AccountsContract.Account(account.Id), retry.Headers.Location?.OriginalString);
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
        Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-20 T05 M-1 a handler cancelled by the disconnect rolls everything back and releases its key")]
    public async Task CancelledHandlerRollsBack()
    {
        var gate = new DisconnectGate(handlerObservesToken: true);
        await using var s = await AccountsApi.SalesRepAsync(_db, gate.Install);
        var session = s.Client.ExportSession();
        var body = AccountsApi.Body();
        var key = AccountsApi.NewKey();

        await DisconnectAsync(s, gate, body, key, TestContext.Current.CancellationToken);

        Assert.Empty(await AccountsApi.IdempotencyRowsAsync(_db.Admin(), key));
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
        Assert.Empty(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));

        using var retryClient = s.Host.NewClient();
        retryClient.ImportSession(session);
        using var retry = await AccountsApi.CreateAsync(retryClient, s.Company, body, key);

        (await AccountsApi.AssertCreatedAsync(retry)).Body.Dispose();
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    /// <summary>Sends the create, drops the client while the handler is held, and waits for the end of the request on the server.</summary>
    private static async Task DisconnectAsync(ApiSession s, DisconnectGate gate, object body, string key, CancellationToken cancellationToken)
    {
        var pending = AccountsApi.CreateAsync(s.Client, s.Company, body, key);
        await gate.Reached.WaitAsync(cancellationToken);
        s.Client.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await gate.RequestEnded.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Holds the first create in its last step, the audit row, until the server has seen the disconnect. The handler then
    /// ends as one on its own token would (success), or as one that observes the request's token (cancelled).
    /// </summary>
    private sealed class DisconnectGate
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly bool _handlerObservesToken;
        private int _used;

        public DisconnectGate(bool handlerObservesToken)
        {
            _handlerObservesToken = handlerObservesToken;
        }

        public Task Reached => _reached.Task;

        public Task RequestEnded => _ended.Task;

        public void Install(IServiceCollection services)
        {
            var writer = services.Last(d => d.ServiceType == typeof(IAuditWriter));
            services.AddScoped<IAuditWriter>(sp =>
                new HoldingAuditWriter(this, (IAuditWriter)ActivatorUtilities.CreateInstance(sp, writer.ImplementationType!)));
        }

        private async Task HoldAsync(CancellationToken requestAborted)
        {
            var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var registration = requestAborted.Register(disconnected.SetResult);
            _reached.SetResult();
            await disconnected.Task;
            if (_handlerObservesToken)
            {
                requestAborted.ThrowIfCancellationRequested();
            }
        }

        /// <summary>Scoped: disposed when the request's scope ends, after the endpoint filter.</summary>
        private sealed class HoldingAuditWriter : IAuditWriter, IDisposable
        {
            private readonly DisconnectGate _gate;
            private readonly IAuditWriter _inner;
            private bool _held;

            public HoldingAuditWriter(DisconnectGate gate, IAuditWriter inner)
            {
                _gate = gate;
                _inner = inner;
            }

            public async Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
            {
                await _inner.AppendAsync(entry, cancellationToken);
                if (entry.Action == AccountsContract.CreatedAction && Interlocked.Exchange(ref _gate._used, 1) == 0)
                {
                    _held = true;
                    await _gate.HoldAsync(cancellationToken);
                }
            }

            public Task AppendAsync(AuditEntry entry, DbTransaction transaction, CancellationToken cancellationToken) =>
                _inner.AppendAsync(entry, transaction, cancellationToken);

            public Task AppendDenialAsync(AuditEntry entry) => _inner.AppendDenialAsync(entry);

            public Task AppendDenialAsync(AuditEntry entry, string floodSubject) => _inner.AppendDenialAsync(entry, floodSubject);

            public void Dispose()
            {
                if (_held)
                {
                    _gate._ended.TrySetResult();
                }
            }
        }
    }
}
