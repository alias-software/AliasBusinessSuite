using System.Data.Common;
using System.Net;
using Alias.Connect.Adapters.Mock;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Connect;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// Backend tests of T05 beyond QA's acceptance tests: one transaction for the account, its audit row and the idempotency
/// record; database conflicts during the claim or the insert that must not surface as a 404 or a 500; body size and page
/// number limits. Real host, PostgreSQL 18.
/// </summary>
public sealed class AccountTransactionTests
{
    private readonly PostgresFixture _db;

    public AccountTransactionTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-08 T05 when the audit row cannot be written, neither the account nor the idempotency record is")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AuditFailureRollsBackEverything(bool withKey)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db, services =>
        {
            var writer = services.Last(d => d.ServiceType == typeof(IAuditWriter));
            services.AddScoped<IAuditWriter>(sp =>
                new FailingAuditWriter((IAuditWriter)ActivatorUtilities.CreateInstance(sp, writer.ImplementationType!)));
        });
        var key = AccountsApi.NewKey();

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(), withKey ? key : null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
        Assert.Empty(await AccountsApi.IdempotencyRowsAsync(_db.Admin(), key));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-20 T05 an expired record deleted by a concurrent duplicate is a retry, not a 404 or a scope violation")]
    public async Task ConcurrentDeleteOfAnExpiredRecordIsRetried()
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        settings[AccountsContract.Settings.IdempotencyLockTimeout] = "00:00:20";
        await using var s = await AccountsApi.SalesRepAsync(_db, settings: settings);
        var key = AccountsApi.NewKey();
        await InsertExpiredRecordAsync(s, key);

        // The other duplicate has deleted the expired record but has not committed: our own delete must wait for it.
        await using var other = new NpgsqlConnection(_db.App());
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await other.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using (var delete = new NpgsqlCommand("DELETE FROM core.idempotency_records WHERE key = @key", other, transaction))
        {
            delete.Parameters.AddWithValue("key", key);
            Assert.Equal(1, await delete.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        }

        var pending = AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(), key);
        await WaitForBlockedBackendAsync(other.ProcessID);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
        using var response = await pending;

        (await AccountsApi.AssertCreatedAsync(response)).Body.Dispose();
        Assert.Equal(201, Assert.Single(await AccountsApi.IdempotencyRowsAsync(_db.Admin(), key)).Status);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.ScopeViolationAction, companyId: s.Company));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-20 T05 the lock timeout covers the key only: a create waiting for another account's code still succeeds")]
    public async Task LockTimeoutDoesNotApplyToTheHandler()
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        settings[AccountsContract.Settings.IdempotencyLockTimeout] = "00:00:00.200";
        await using var s = await AccountsApi.SalesRepAsync(_db, settings: settings);
        await using var other = new NpgsqlConnection(_db.App());
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await other.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO crm.accounts (id, company_id, name, code, country_code, source, created_at, updated_at)
            VALUES (@id, @company, 'Concurrent', 'LOCK-1', 'MA', 'manual', now(), now())
            """,
            other,
            transaction))
        {
            insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insert.Parameters.AddWithValue("company", s.Company);
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var pending = AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "LOCK-1"), AccountsApi.NewKey());
        await WaitForBlockedBackendAsync(other.ProcessID);
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken); // five times the lock timeout
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        using var response = await pending;

        (await AccountsApi.AssertCreatedAsync(response)).Body.Dispose();
    }

    [Theory(DisplayName = "T05 a lock timeout of zero (PostgreSQL: wait forever) or above 30 s stops the host from starting")]
    [InlineData("00:00:00")]
    [InlineData("00:01:00")]
    public async Task InvalidLockTimeoutFailsStartup(string value)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        settings[AccountsContract.Settings.IdempotencyLockTimeout] = value;
        await using var host = new CrmHost(_db.App(), settings: settings);

        var exception = await host.StartRefusalAsync();

        Assert.NotNull(exception);
        Assert.Contains(AccountsContract.Settings.IdempotencyLockTimeout, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-04 T05 a body over 64 KB is a malformed_body 400")]
    public async Task OversizedBodyIs400()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("extra", new string('x', 64 * 1024)));

        using var problem = await Api.AssertProblemAsync(response, AccountsContract.Problems.MalformedBody);
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-05 T05 the largest page number is a page past the end, not an overflow")]
    public async Task LargestPageNumberIsEmpty()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Un");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?page=2147483647&pageSize=100");

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal(0, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(1, json.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact(DisplayName = "AT-M1-04 T05 L-4 the CRM port rejects an inner line feed in a name with the runtime's control-character reason")]
    public async Task PortRejectsLineFeedInName()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0009", MockErp.Fields.Name, "Atlas\nNégoce", MockErp.FixtureBase.AddMinutes(9));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal("invalid:control-character", Assert.Single(await h.DeadLettersAsync()).Reason);
    }

    private Task<int> InsertExpiredRecordAsync(ApiSession s, string key) =>
        Sql.ExecAsync(
            _db.App(),
            """
            INSERT INTO core.idempotency_records (id, company_id, principal_id, operation, key, request_fingerprint,
                response_status_code, response_headers, response_body, created_at, expires_at)
            VALUES (@id, @company, @principal, @operation, @key, @fingerprint, 201, '{}'::jsonb, '{}',
                now() - interval '2 days', now() - interval '1 day')
            """,
            ("id", Guid.CreateVersion7()),
            ("company", s.Company),
            ("principal", s.User.Id),
            ("operation", AccountsContract.CreateOperation),
            ("key", key),
            ("fingerprint", new byte[32]));

    /// <summary>Waits until PostgreSQL reports a session blocked by <paramref name="blocker"/> (no fixed delay).</summary>
    private async Task WaitForBlockedBackendAsync(int blocker)
    {
        while (await Sql.ScalarAsync<long>(
            _db.Admin(),
            "SELECT count(*) FROM pg_stat_activity WHERE @blocker = ANY(pg_blocking_pids(pid))",
            ("blocker", blocker)) == 0)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Fails the success row; denials go to the real writer.</summary>
    private sealed class FailingAuditWriter : IAuditWriter
    {
        private readonly IAuditWriter _inner;

        public FailingAuditWriter(IAuditWriter inner)
        {
            _inner = inner;
        }

        public Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken) =>
            entry.Action == AccountsContract.CreatedAction
                ? throw new InvalidOperationException("synthetic audit failure")
                : _inner.AppendAsync(entry, cancellationToken);

        public Task AppendAsync(AuditEntry entry, DbTransaction transaction, CancellationToken cancellationToken) =>
            _inner.AppendAsync(entry, transaction, cancellationToken);

        public Task AppendDenialAsync(AuditEntry entry) => _inner.AppendDenialAsync(entry);

        public Task AppendDenialAsync(AuditEntry entry, string floodSubject) => _inner.AppendDenialAsync(entry, floodSubject);
    }
}
