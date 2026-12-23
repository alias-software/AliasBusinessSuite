using Alias.Core.AspNetCore.Persistence;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// Review round 1 H-01, deterministic (review round 3, T03-L3): the audit writer persists only its own row. The state a
/// lost concurrency race leaves behind — a user modification still pending on the request's <see cref="CoreDbContext"/>
/// whose concurrency stamp is stale because another request changed the row — is built by hand: the user is loaded and
/// modified on the request context, then the row's stamp is changed on a second connection. Appending an audit row must
/// persist it, must not throw, and must neither flush nor discard the pending change. A writer that saved through the
/// request context would replay the stale update (<see cref="DbUpdateConcurrencyException"/>, the original 500) and lose
/// the audit row. <see cref="LoginConcurrencyTests"/> covers the same path end to end, but depends on timing.
/// </summary>
public sealed class AuditWriterIsolationTests
{
    private readonly PostgresFixture _db;

    public AuditWriterIsolationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-01 the audit writer persists its row without flushing a stale pending user change of the request context")]
    public async Task AuditWriterDoesNotFlushPendingChangesOfTheRequestContext()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        await using var host = new CrmHost(_db.App());
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditWriter>();

        // A failed-attempt update that lost the race: modified on the request context, stamp changed out of band.
        var tracked = await db.Users.SingleAsync(u => u.Id == user.Id, cancellationToken);
        tracked.AccessFailedCount = 4;
        tracked.ConcurrencyStamp = Guid.NewGuid().ToString();
        await Sql.ExecAsync(
            _db.App(),
            "UPDATE core.users SET concurrency_stamp = @stamp WHERE id = @id",
            ("stamp", Guid.NewGuid().ToString()),
            ("id", user.Id));

        var failure = await Record.ExceptionAsync(() => audit.AppendAsync(
            new AuditEntry(AuditActions.Login, AuditOutcomes.Denied, user.Id, AuditActors.Anonymous, null, "user", user.Id.ToString("D")),
            cancellationToken));

        Assert.Null(failure);
        Assert.Equal(1, await AuthData.AuditCountAsync(_db.Admin(), user.Id, null, "denied", user.Id.ToString("D"), AuditActions.Login));

        // The pending change was neither written nor dropped: it is still the caller's to save or discard.
        Assert.Equal(0, await Sql.ScalarAsync<int>(_db.App(), "SELECT access_failed_count FROM core.users WHERE id = @id", ("id", user.Id)));
        Assert.Equal(EntityState.Modified, db.Entry(tracked).State);
        Assert.True(db.ChangeTracker.HasChanges());
    }
}
