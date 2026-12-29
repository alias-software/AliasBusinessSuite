using System.Collections.Concurrent;
using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Abstractions.Profiles;
using Alias.Connect.Runtime;
using Alias.Connect.Runtime.Persistence;
using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Security gate F-10 (T04 handover, T06a M-2): the contexts of the Connect runtime and of the CRM upsert port are company
/// scoped. Behavioural: the host's own runner and port, in a DI scope whose company is A, can neither read nor write B's rows
/// even when the caller passes B's company id. The architecture part is <c>DbContextConstructionTests</c>.
/// </summary>
public sealed class SyncCompanyScopeTests
{
    /// <summary>Marks the async flow of one run, so that contexts of parallel tests are not recorded.</summary>
    private static readonly AsyncLocal<object?> Flow = new();

    private readonly PostgresFixture _db;

    public SyncCompanyScopeTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-16 F-10 in scope A a run requested for company B finds no connection, calls no ERP and writes nothing in B")]
    public async Task RunnerInScopeACannotSyncB()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var connectionB = await s.ConnectionAsync(companyId: companyB);
        using var scope = AuditData.Scope(s.Host, s.Company);
        var runner = ConnectApi.Service<SyncRunner>(scope);

        var result = await runner.RunAsync(ConnectApi.Request(companyB, connectionB), TestContext.Current.CancellationToken);

        Assert.IsType<SyncConnectionNotFound>(result);
        await AssertNothingInAsync(s, companyB, connectionB);

        // Positive control: the same request in scope B runs.
        using var scopeB = AuditData.Scope(s.Host, companyB);
        var control = await ConnectApi.Service<SyncRunner>(scopeB).RunAsync(ConnectApi.Request(companyB, connectionB), TestContext.Current.CancellationToken);
        Assert.Equal("succeeded", Assert.IsType<SyncRunFinished>(control).Run.Status);
    }

    [Fact(DisplayName = "AT-M1-16 F-10 without a company scope a run finds no connection and writes nothing (fail closed)")]
    public async Task RunnerWithoutScopeFindsNothing()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        using var scope = AuditData.Scope(s.Host, null);
        var runner = ConnectApi.Service<SyncRunner>(scope);

        var result = await runner.RunAsync(ConnectApi.Request(s.Company, connection), TestContext.Current.CancellationToken);

        Assert.IsType<SyncConnectionNotFound>(result);
        await AssertNothingInAsync(s, s.Company, connection);
    }

    [Fact(DisplayName = "AT-M1-16 F-10 every module context used by a run and its CRM port carries the scope of company A")]
    public async Task EveryContextOfARunIsScoped()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        using var scope = AuditData.Scope(s.Host, s.Company);
        var runner = ConnectApi.Service<SyncRunner>(scope);
        var used = new ConcurrentBag<(Type Context, Guid? Company)>();
        var marker = new object();
        using var recorder = new SqlCommandRecorder(context =>
        {
            if (context is ConnectDbContext or CrmDbContext && Flow.Value == marker)
            {
                used.Add((context.GetType(), CompanyScopeOptionsExtension.ScopeOf(context.GetService<IDbContextOptions>())?.CompanyId));
            }

            return false;
        });

        Flow.Value = marker;
        var result = await runner.RunAsync(ConnectApi.Request(s.Company, connection), TestContext.Current.CancellationToken);
        Flow.Value = null;

        Assert.Equal("succeeded", Assert.IsType<SyncRunFinished>(result).Run.Status);
        Assert.Contains(used, u => u.Context == typeof(ConnectDbContext));
        Assert.Contains(used, u => u.Context == typeof(CrmDbContext));
        Assert.All(used, u => Assert.Equal(s.Company, u.Company));
    }

    [Theory(DisplayName = "AT-M1-16 F-10 the CRM port refuses to create an account for company B in scope A, or without a scope")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PortRefusesAForeignCreate(bool scoped)
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var connectionB = await s.ConnectionAsync(companyId: companyB);

        var exception = await Record.ExceptionAsync(() =>
            UpsertAsync(s, scoped ? s.Company : null, Upsert(companyB, connectionB, linkedAccount: null)));

        // A missing registration must be reported as such, not as a wrong exception type.
        Assert.False(exception is Xunit.Sdk.XunitException, exception?.Message);
        Assert.IsType<CompanyScopeViolationException>(exception);
        await AssertNothingInAsync(s, companyB, connectionB);
    }

    [Fact(DisplayName = "AT-M1-16 F-10 the CRM port in scope A does not see a linked account of company B, whatever company the request names")]
    public async Task PortDoesNotSeeAForeignLinkedAccount()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var connectionB = await s.ConnectionAsync(companyId: companyB);
        var accountB = await TestData.AccountAsync(_db.App(), companyB, "B-1");

        foreach (var company in new[] { companyB, s.Company })
        {
            var result = await UpsertAsync(s, s.Company, Upsert(company, connectionB, accountB));

            Assert.Equal(AccountUpsertOutcome.Rejected, result.Outcome);
            Assert.Equal("linked-account-missing", result.RejectionReason);
        }

        Assert.Equal("Client test", await AuditData.AccountNameAsync(_db.App(), accountB));

        // Positive control: scope B updates it.
        Assert.Equal(AccountUpsertOutcome.Updated, (await UpsertAsync(s, companyB, Upsert(companyB, connectionB, accountB))).Outcome);
        Assert.Equal("Client F-10", await AuditData.AccountNameAsync(_db.App(), accountB));
    }

    private static AccountUpsertRequest Upsert(Guid company, Guid connection, Guid? linkedAccount) =>
        new(
            company,
            connection,
            Guid.CreateVersion7(),
            "F0001",
            linkedAccount,
            new[] { new AccountFieldValue(AccountField.Name, "Client F-10", FieldOwner.Erp) });

    /// <summary>Calls the host's port in a scope of <paramref name="scopeCompany"/>, in a transaction committed on success.</summary>
    private async Task<AccountUpsertResult> UpsertAsync(ConnectSession s, Guid? scopeCompany, AccountUpsertRequest request)
    {
        var ct = TestContext.Current.CancellationToken;
        using var scope = AuditData.Scope(s.Host, scopeCompany);
        var port = ConnectApi.Service<IAccountUpsertPort>(scope);
        await using var connection = new NpgsqlConnection(_db.App());
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var result = await port.UpsertAsync(request, transaction, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private async Task AssertNothingInAsync(ConnectSession s, Guid company, Guid connection)
    {
        Assert.Empty(await s.RunsAsync(connection));
        Assert.Equal(0, s.Erp.CallCount);
        Assert.Equal(0L, await Sql.ScalarAsync<long>(_db.App(), "SELECT count(*) FROM crm.accounts WHERE company_id = @c", ("c", company)));
        Assert.Equal(0L, await Sql.ScalarAsync<long>(
            _db.App(), "SELECT count(*) FROM connect.external_links WHERE company_id = @c", ("c", company)));
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), "crm.account.created", companyId: company));
    }
}
