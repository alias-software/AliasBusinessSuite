using System.Diagnostics;
using System.Net;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// S-05 hardening (security scan finding, lead instruction on T04): the company id of a denial is part of the flood-control
/// key only when it is the request's validated active company. A user who sends <c>X-Alias-Company</c> with a new random
/// company id on every request (each a <c>core.company.access_denied</c> denial) cannot get a fresh limiter per request,
/// nor fill the partition table and push other users into the shared overflow limiter. The rows still record the
/// attempted company id.
/// </summary>
public sealed class DenialFloodControlCompanyRotationTests
{
    private const string CompanyAccessDenied = "core.company.access_denied";

    private readonly PostgresFixture _db;

    public DenialFloodControlCompanyRotationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "S-05 50 company-denied requests with a different random company id each write at most 11 rows for that user; another user is unaffected")]
    public async Task RotatingUnvalidatedCompanyIdsDoesNotBypassFloodControl()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var attacker = await AuthData.UserAsync(_db.App(), (company, reader));
        var other = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App());
        using var attackerClient = host.NewClient();
        using var otherClient = host.NewClient();
        await attackerClient.LoginOkAsync(attacker);
        await otherClient.LoginOkAsync(other);
        var attempted = new List<Guid>();

        var stopwatch = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++)
        {
            var randomCompany = Guid.NewGuid();
            attempted.Add(randomCompany);
            using var response = await attackerClient.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: randomCompany);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.True(stopwatch.Elapsed < AuditContract.DenialWindow, $"inconclusive: 50 requests took {stopwatch.Elapsed}, longer than one window");
        var denials = await AuditData.RowsAsync(_db.Admin(), CompanyAccessDenied, attacker.Id, outcome: AuditOutcomes.Denied);
        var throttled = await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, attacker.Id);
        Assert.Equal(AuditContract.DenialPermitLimit, denials.Count);
        Assert.InRange(denials.Count + throttled.Count, 1, AuditContract.DenialPermitLimit + 1);
        Assert.All(denials, row => Assert.Contains(row.CompanyId!.Value, attempted));

        // Another user's denials still pass the limiter normally afterwards (own key, partitions not exhausted).
        for (var i = 0; i < 3; i++)
        {
            using var response = await otherClient.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(3, (await AuditData.RowsAsync(_db.Admin(), CompanyAccessDenied, other.Id, outcome: AuditOutcomes.Denied)).Count);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.DenialsThrottledAction, other.Id));
    }
}
