using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Connect;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-16 (QA gap; security review round 2 F-11): a company-scope violation logs one <c>CompanyScopeViolation</c> warning
/// (EventId 4102) with the entity type and the endpoint's route pattern — never the request path, which the caller controls
/// (log forging) and which may carry the foreign id.
/// </summary>
public sealed class ScopeViolationLogTests
{
    private readonly PostgresFixture _db;

    public ScopeViolationLogTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-16 F-11 a scope violation logs one CompanyScopeViolation warning with the route pattern, not the request path")]
    public async Task ScopeViolationWarningCarriesTheRoutePattern()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader));
        var foreignId = await TestData.AccountAsync(_db.App(), companyB);
        var probe = new ForeignWriteProbe(foreignId, companyB, remove: true);
        var logs = new CapturingLoggerProvider();
        await using var host = new CrmHost(_db.App(), services =>
        {
            services.AddSingleton<IStartupFilter>(probe);
            services.AddSingleton<ILoggerProvider>(logs);
        });
        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        var marker = "injected-" + Guid.CreateVersion7().ToString("N");

        using var response = await client.SendAsync(HttpMethod.Post, ForeignWriteProbe.Path + "/" + marker, company: companyA);

        await Api.AssertProblemAsync(response, AuthContract.Problems.NotFound);
        var warning = Assert.Single(logs.Entries, e => e.Contains(" CompanyScopeViolation ", StringComparison.Ordinal));
        Assert.StartsWith("Warning ", warning, StringComparison.Ordinal);
        Assert.Contains("Account", warning, StringComparison.Ordinal);
        Assert.Contains(ForeignWriteProbe.RoutePattern, warning, StringComparison.Ordinal);
        Assert.DoesNotContain(marker, warning, StringComparison.Ordinal);
        Assert.DoesNotContain(foreignId.ToString("D"), warning, StringComparison.OrdinalIgnoreCase);
    }
}
