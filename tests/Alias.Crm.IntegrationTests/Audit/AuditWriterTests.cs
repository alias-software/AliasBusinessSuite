using System.Net;
using Alias.Core.Audit;
using Alias.Core.Domain;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-08 (T04 part, ADR-0006): content of an audit row; the writer joins the request's unit of work (rollback → no row,
/// commit → exactly one, together with the CRM change it describes); the explicit-transaction overload used by Connect;
/// an append never saves other pending tracked changes (H-01, also on the CRM context); a denial persists although the
/// request's transaction rolls back. ("Create writes exactly one event" is completed by T05.)
/// </summary>
public sealed class AuditWriterTests
{
    private readonly PostgresFixture _db;

    public AuditWriterTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-08 an audit row carries actor id and display, action, object, company, UTC time from the host clock, outcome and the W3C trace id")]
    public async Task AuditRowCarriesTheRequiredFields()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var admin = await AuthData.UserAsync(_db.App(), (company, manager));
        var target = await AuthData.UserAsync(_db.App(), (company, reader));
        var clock = new ManualTimeProvider(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        await using var host = new CrmHost(_db.App(), services => services.AddSingleton<TimeProvider>(clock));
        using var client = host.NewClient();
        await client.StartSessionAsync(admin);
        clock.Advance(TimeSpan.FromSeconds(7));
        var (traceParent, traceId) = AuditData.NewTraceParent();

        using var response = await client.SendAsync(
            HttpMethod.Post,
            AuthContract.RevokeSessions(target.Id),
            company: company,
            headers: new Dictionary<string, string> { ["traceparent"] = traceParent });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuthContract.RevokeSessionsAuditAction, admin.Id, company));
        Assert.Equal(admin.UserName, row.ActorDisplay);
        Assert.Equal("user", row.ObjectType);
        Assert.Equal(target.Id.ToString("D"), row.ObjectId);
        Assert.Equal(AuditOutcomes.Success, row.Outcome);
        Assert.Equal(clock.GetUtcNow(), row.OccurredAt);
        Assert.Equal(TimeSpan.Zero, row.OccurredAt.Offset);
        Assert.Equal(traceId, row.CorrelationId);
    }

    [Theory(DisplayName = "AT-M1-08 an audit append joins the unit-of-work transaction with the CRM change it describes (rollback leaves no row, commit exactly one)")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuditAppendJoinsTheUnitOfWork(bool commit)
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var objectId = "t04-uow-" + Guid.CreateVersion7().ToString("N");
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var crm = services.GetRequiredService<CrmDbContext>();
        var audit = services.GetRequiredService<IAuditWriter>();
        var account = AuditData.NewAccount(company);

        await unitOfWork.BeginAsync(ct);
        crm.Accounts.Add(account);
        await crm.SaveChangesAsync(ct);
        await audit.AppendAsync(Entry(company, objectId), ct);
        if (commit)
        {
            await unitOfWork.CommitAsync(ct);
        }
        else
        {
            await unitOfWork.RollbackAsync(ct);
        }

        var expected = commit ? 1 : 0;
        Assert.Equal(expected, await AuditData.AccountCountAsync(_db.App(), account.Id));
        Assert.Equal(expected, (await AuditData.RowsAsync(_db.Admin(), objectId: objectId)).Count);
    }

    [Theory(DisplayName = "AT-M1-08 the explicit-transaction audit append commits and rolls back with the given transaction")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitTransactionAppendFollowsTheTransaction(bool commit)
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var objectId = "t04-explicit-" + Guid.CreateVersion7().ToString("N");
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, companyId: null);
        var audit = scope.ServiceProvider.GetRequiredService<IAuditWriter>();
        await using var connection = new NpgsqlConnection(_db.App());
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await audit.AppendAsync(
            new AuditEntry("connect.test.synced", AuditOutcomes.Success, null, AuditContract.SystemConnectActor, company, "crm.account", objectId),
            transaction,
            ct);
        if (commit)
        {
            await transaction.CommitAsync(ct);
        }
        else
        {
            await transaction.RollbackAsync(ct);
        }

        var rows = await AuditData.RowsAsync(_db.Admin(), objectId: objectId);
        Assert.Equal(commit ? 1 : 0, rows.Count);
        if (commit)
        {
            var row = rows[0];
            Assert.Equal(AuditContract.SystemConnectActor, row.ActorDisplay);
            Assert.Null(row.ActorId);
            Assert.Equal(company, row.CompanyId);
            Assert.Null(row.ClientIp);
        }
    }

    [Fact(DisplayName = "AT-M1-08 an audit append does not save pending tracked changes of the request's CRM context, in or out of a unit of work (H-01)")]
    public async Task AuditAppendDoesNotSavePendingCrmChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var existing = await TestData.AccountAsync(_db.App(), company);
        var originalName = await AuditData.AccountNameAsync(_db.App(), existing);
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);
        var services = scope.ServiceProvider;
        var crm = services.GetRequiredService<CrmDbContext>();
        var audit = services.GetRequiredService<IAuditWriter>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();

        var tracked = await crm.Accounts.SingleAsync(a => a.Id == existing, ct);
        tracked.Name = "Nom en attente (non sauvegardé)";
        var pendingNew = AuditData.NewAccount(company);
        crm.Accounts.Add(pendingNew);

        // Outside a unit of work: the append writes in its own short transaction.
        await audit.AppendAsync(Entry(company, "t04-h01-a-" + existing.ToString("N")), ct);

        // Inside a unit of work that commits without the caller saving its CRM changes.
        await unitOfWork.BeginAsync(ct);
        await audit.AppendAsync(Entry(company, "t04-h01-b-" + existing.ToString("N")), ct);
        await unitOfWork.CommitAsync(ct);

        Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: "t04-h01-a-" + existing.ToString("N")));
        Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: "t04-h01-b-" + existing.ToString("N")));
        Assert.Equal(originalName, await AuditData.AccountNameAsync(_db.App(), existing));
        Assert.Equal(0, await AuditData.AccountCountAsync(_db.App(), pendingNew.Id));
        Assert.Equal(EntityState.Modified, crm.Entry(tracked).State);
        Assert.Equal(EntityState.Added, crm.Entry(pendingNew).State);
    }

    [Fact(DisplayName = "AT-M1-08 a denial row persists although the request's transaction rolls back")]
    public async Task DenialPersistsWhenTheRequestTransactionRollsBack()
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var actor = Guid.CreateVersion7();
        var deniedObject = "t04-denied-" + actor.ToString("N");
        var successObject = "t04-success-" + actor.ToString("N");
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var audit = services.GetRequiredService<IAuditWriter>();

        await unitOfWork.BeginAsync(ct);
        await audit.AppendAsync(Entry(company, successObject), ct);
        await audit.AppendDenialAsync(
            new AuditEntry("t04.test.denied", AuditOutcomes.Denied, actor, "t04.denied@demo.alias.example", company, "test", deniedObject));
        await unitOfWork.RollbackAsync(ct);

        var denial = Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: deniedObject));
        Assert.Equal(AuditOutcomes.Denied, denial.Outcome);
        Assert.Equal(actor, denial.ActorId);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), objectId: successObject));
    }

    [Theory(DisplayName = "AT-M1-08 F-13 long object ids and actor names are cut on a character boundary (no split surrogate pair), counted as PostgreSQL counts characters")]
    [InlineData(99, 100)]
    [InlineData(100, 100)]
    [InlineData(150, 100)]
    public async Task TruncationKeepsSurrogatePairsWhole(int letters, int expectedLength)
    {
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var actor = Guid.CreateVersion7();
        var objectId = new string('q', letters) + "\U0001F600";
        var actorDisplay = new string('a', 199) + "\U0001F600" + "z";
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);

        await scope.ServiceProvider.GetRequiredService<IAuditWriter>().AppendAsync(
            new AuditEntry("t04.test.truncated", AuditOutcomes.Success, actor, actorDisplay, company, "test", objectId),
            ct);

        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), actorId: actor));
        Assert.Equal(expectedLength, row.ObjectId!.EnumerateRunes().Count());
        Assert.Equal(letters < 100 ? objectId : new string('q', 100), row.ObjectId);
        Assert.Equal(new string('a', 199) + "\U0001F600", row.ActorDisplay);
    }

    private static AuditEntry Entry(Guid company, string objectId) =>
        new("t04.test.changed", AuditOutcomes.Success, Guid.CreateVersion7(), "t04.writer@demo.alias.example", company, "test", objectId);
}
