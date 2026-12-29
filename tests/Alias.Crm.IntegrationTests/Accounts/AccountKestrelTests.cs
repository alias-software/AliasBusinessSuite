using System.Text.Json;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// Accounts API cases that need a real server (<see cref="LoopbackKestrel"/>): the empty <c>Idempotency-Key</c> header of
/// AT-M1-04 and a client that disconnects during a create (AT-M1-20). Real host, Kestrel on loopback, PostgreSQL 18.
/// </summary>
public sealed class AccountKestrelTests
{
    private readonly PostgresFixture _db;

    public AccountKestrelTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(Timeout = 120_000, DisplayName = "AT-M1-04 an empty Idempotency-Key header sent to Kestrel returns 400 validation.idempotency_key on field Idempotency-Key and writes nothing")]
    [InlineData("Idempotency-Key:")]
    [InlineData("Idempotency-Key:   ")]
    public async Task EmptyIdempotencyKeyIs400(string headerLine)
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await using var kestrel = LoopbackKestrel.Start(_db.App());
        var json = JsonSerializer.Serialize(AccountsApi.Body());

        using (var response = await kestrel.ExchangeAsync(kestrel.CreateRequest(s, json, headerLine)))
        {
            using var problem = await AccountsApi.AssertValidationAsync(
                response,
                new FieldError(AccountsContract.IdempotencyHeader, AccountsContract.FieldKeys.IdempotencyKey));
        }

        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));

        // Control: only the empty header made the difference.
        using var without = await kestrel.ExchangeAsync(kestrel.CreateRequest(s, json));
        (await AccountsApi.AssertCreatedAsync(without)).Body.Dispose();
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-20 a client that disconnects during a create leaves no account, audit row or record; the same key then gives 201")]
    public async Task DisconnectDuringCreateReleasesTheKey()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await using var kestrel = LoopbackKestrel.Start(_db.App());
        var key = AccountsApi.NewKey();
        var json = JsonSerializer.Serialize(AccountsApi.Body("Client parti").With("code", "GONE-1"));
        var request = kestrel.CreateRequest(s, json, AccountsContract.IdempotencyHeader + ": " + key);

        // An uncommitted account with the same code blocks the create after it has claimed the key.
        await using var other = new NpgsqlConnection(_db.App());
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await other.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO crm.accounts (id, company_id, name, code, country_code, source, created_at, updated_at)
            VALUES (@id, @company, 'Concurrent', 'GONE-1', 'MA', 'manual', now(), now())
            """,
            other,
            transaction))
        {
            insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insert.Parameters.AddWithValue("company", s.Company);
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        using (var client = await kestrel.SendAsync(request))
        {
            await WaitForBlockedBackendsAsync(other.ProcessID, blocked: true);
            client.Client.LingerState = new System.Net.Sockets.LingerOption(true, 0); // reset, as when a browser is killed
        }

        // The abort cancels the statement while the blocker still holds the code: nothing waits on it any more.
        await WaitForBlockedBackendsAsync(other.ProcessID, blocked: false);
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
        Assert.Empty(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
        Assert.Empty(await AccountsApi.IdempotencyRowsAsync(_db.Admin(), key));

        using var retry = await kestrel.ExchangeAsync(request);
        (await AccountsApi.AssertCreatedAsync(retry)).Body.Dispose();
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
        Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
    }

    private async Task WaitForBlockedBackendsAsync(int blocker, bool blocked)
    {
        while (await Sql.ScalarAsync<long>(
            _db.Admin(),
            "SELECT count(*) FROM pg_stat_activity WHERE @blocker = ANY(pg_blocking_pids(pid))",
            ("blocker", blocker)) > 0 != blocked)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}
