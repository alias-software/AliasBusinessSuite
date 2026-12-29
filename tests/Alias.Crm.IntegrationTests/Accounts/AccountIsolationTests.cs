using System.Net;
using System.Text.Json;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// AT-M1-06 (cross-company isolation on the accounts API) and AT-M1-07 (ReadOnly role), plus the authentication and
/// company-context negatives of the three accounts endpoints. Real host, PostgreSQL 18.
/// </summary>
public sealed class AccountIsolationTests
{
    private readonly PostgresFixture _db;

    public AccountIsolationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-06 a user of A requesting B's account id gets the same 404 as for an unknown id")]
    public async Task ForeignIdIs404LikeUnknownId()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var foreign = await AccountsApi.SeedAccountAsync(_db.App(), companyB, "Compte de B");

        using var foreignResponse = await AccountsApi.GetAsync(s.Client, s.Company, foreign);
        using var unknownResponse = await AccountsApi.GetAsync(s.Client, s.Company, Guid.CreateVersion7());

        using var foreignProblem = await Api.AssertProblemAsync(foreignResponse, AuthContract.Problems.NotFound);
        using var unknownProblem = await Api.AssertProblemAsync(unknownResponse, AuthContract.Problems.NotFound);
        Assert.Equal(Comparable(unknownProblem.RootElement), Comparable(foreignProblem.RootElement));
        Assert.DoesNotContain(foreign.ToString("D"), foreignProblem.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Compte de B", foreignProblem.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-06 the list in A never contains B's rows, with or without a search matching them")]
    public async Task ListNeverContainsForeignRows()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        for (var i = 0; i < 3; i++)
        {
            await AccountsApi.SeedAccountAsync(_db.App(), companyB, "Partagé B " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "SHARED-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var own = await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Partagé A", "SHARED-A");

        foreach (var query in new[] { string.Empty, "?search=Partag", "?search=SHARED", "?pageSize=100" })
        {
            using var response = await AccountsApi.ListAsync(s.Client, s.Company, query);
            using var json = await Api.AssertOkJsonAsync(response);
            var ids = json.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
            Assert.Equal(new[] { own }, ids);
            Assert.Equal(1, json.RootElement.GetProperty("totalCount").GetInt32());
        }
    }

    [Fact(DisplayName = "AT-M1-06 a multi-company user sees only the active company's accounts")]
    public async Task MultiCompanyUserSeesOnlyActiveCompany()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var role = await AccountsApi.SalesRepRoleAsync(_db.App());
        var user = await AuthData.UserAsync(_db.App(), (companyA, role), (companyB, role));
        var inA = await AccountsApi.SeedAccountAsync(_db.App(), companyA, "Compte A");
        var inB = await AccountsApi.SeedAccountAsync(_db.App(), companyB, "Compte B");
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using (var listA = await AccountsApi.ListAsync(client, companyA))
        using (var jsonA = await Api.AssertOkJsonAsync(listA))
        {
            Assert.Equal(new[] { inA }, jsonA.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
        }

        using (var listB = await AccountsApi.ListAsync(client, companyB))
        using (var jsonB = await Api.AssertOkJsonAsync(listB))
        {
            Assert.Equal(new[] { inB }, jsonB.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
        }

        using (var bFromA = await AccountsApi.GetAsync(client, companyA, inB))
        {
            using var problem = await Api.AssertProblemAsync(bFromA, AuthContract.Problems.NotFound);
        }

        using var bFromB = await AccountsApi.GetAsync(client, companyB, inB);
        using var ok = await Api.AssertOkJsonAsync(bFromB);
    }

    [Fact(DisplayName = "AT-M1-06 a multi-company user creates in the active company only")]
    public async Task MultiCompanyUserCreatesInActiveCompany()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var role = await AccountsApi.SalesRepRoleAsync(_db.App());
        var user = await AuthData.UserAsync(_db.App(), (companyA, role), (companyB, role));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using var response = await AccountsApi.CreateAsync(client, companyB, AccountsApi.Body().With("companyId", companyA));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        json.Dispose();
        Assert.Equal(companyB, (await AccountsApi.AccountAsync(_db.App(), id))!.CompanyId);
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), companyA));
    }

    [Fact(DisplayName = "AT-M1-06 companyId in the request body is ignored: the row is in the active company A")]
    public async Task BodyCompanyIdIsIgnored()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("companyId", companyB).With("CompanyId", companyB));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        json.Dispose();
        Assert.Equal(s.Company, (await AccountsApi.AccountAsync(_db.App(), id))!.CompanyId);
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), companyB));
        Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
        Assert.Empty(await AccountsApi.CreatedRowsAsync(_db.Admin(), companyB));
    }

    [Theory(DisplayName = "AT-M1-06 a header naming a non-member company returns 403 with one audited denial and no change")]
    [InlineData("POST")]
    [InlineData("GET list")]
    [InlineData("GET id")]
    public async Task NonMemberCompanyHeaderIs403AndAudited(string call)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var inB = await AccountsApi.SeedAccountAsync(_db.App(), companyB, "Compte de B");

        using var response = call switch
        {
            "POST" => await AccountsApi.CreateAsync(s.Client, companyB, AccountsApi.Body(), idempotencyKey: AccountsApi.NewKey()),
            "GET list" => await AccountsApi.ListAsync(s.Client, companyB),
            _ => await AccountsApi.GetAsync(s.Client, companyB, inB),
        };

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.CompanyDenied);
        Assert.Equal(1, await AuthData.AuditCountAsync(_db.Admin(), s.User.Id, companyB, AuditOutcomes.Denied));
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), companyB));
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Theory(DisplayName = "AT-M1-06 without a company header the accounts endpoints return 403")]
    [InlineData("POST")]
    [InlineData("GET list")]
    [InlineData("GET id")]
    public async Task NoCompanyHeaderIs403(string call)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var own = await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Compte A");

        using var response = call switch
        {
            "POST" => await AccountsApi.CreateAsync(s.Client, null, AccountsApi.Body()),
            "GET list" => await AccountsApi.ListAsync(s.Client, null),
            _ => await AccountsApi.GetAsync(s.Client, null, own),
        };

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Theory(DisplayName = "AT-M1-06 without a session the accounts endpoints return 401 problem details")]
    [InlineData("POST")]
    [InlineData("GET list")]
    [InlineData("GET id")]
    public async Task WithoutSessionIs401(string call)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var own = await AccountsApi.SeedAccountAsync(_db.App(), company, "Compte A");
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        using var response = call switch
        {
            "POST" => await AccountsApi.CreateAsync(client, company, AccountsApi.Body(), antiforgery: false),
            "GET list" => await AccountsApi.ListAsync(client, company),
            _ => await AccountsApi.GetAsync(client, company, own),
        };

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Unauthenticated);
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), company));
    }

    [Fact(DisplayName = "AT-M1-06 a create without an antiforgery token returns 400 antiforgery-invalid and creates nothing")]
    public async Task CreateWithoutAntiforgeryIs400()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(), antiforgery: false);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.AntiforgeryInvalid);
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
        Assert.Empty(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-07 a ReadOnly user's create returns 403 with one audited denial naming crm.accounts.create and no account")]
    public async Task ReadOnlyCreateIs403AndAudited()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AccountsApi.ReadOnlyRoleAsync(_db.App());
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(user);

        using var response = await AccountsApi.CreateAsync(client, company, AccountsApi.Body());

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);
        var denial = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuthorizationDeniedAction, user.Id, company));
        Assert.Equal(AuditOutcomes.Denied, denial.Outcome);
        Assert.Equal(AccountsContract.CreatePermission, denial.ObjectId);
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), company));
        Assert.Empty(await AccountsApi.CreatedRowsAsync(_db.Admin(), company));
    }

    [Fact(DisplayName = "AT-M1-07 a ReadOnly user reads the list and an account with 200")]
    public async Task ReadOnlyReadIs200()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AccountsApi.ReadOnlyRoleAsync(_db.App());
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        var own = await AccountsApi.SeedAccountAsync(_db.App(), company, "Compte lisible");
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using (var list = await AccountsApi.ListAsync(client, company))
        using (var json = await Api.AssertOkJsonAsync(list))
        {
            Assert.Equal(1, json.RootElement.GetProperty("totalCount").GetInt32());
        }

        using var get = await AccountsApi.GetAsync(client, company, own);
        using var item = await Api.AssertOkJsonAsync(get);
        Assert.Equal("Compte lisible", item.RootElement.GetProperty("name").GetString());
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuthorizationDeniedAction, user.Id, company));
    }

    [Fact(DisplayName = "AT-M1-07 a user without crm.accounts.read gets 403 on the list and on get")]
    public async Task WithoutReadPermissionIs403()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        var own = await AccountsApi.SeedAccountAsync(_db.App(), company, "Compte caché");
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using (var list = await AccountsApi.ListAsync(client, company))
        {
            using var problem = await Api.AssertProblemAsync(list, AuthContract.Problems.Forbidden);
        }

        using var get = await AccountsApi.GetAsync(client, company, own);
        using var getProblem = await Api.AssertProblemAsync(get, AuthContract.Problems.Forbidden);
        var denials = await AuditData.RowsAsync(_db.Admin(), AuditContract.AuthorizationDeniedAction, user.Id, company);
        Assert.Equal(2, denials.Count);
        Assert.All(denials, d => Assert.Equal(AccountsContract.ReadPermission, d.ObjectId));
    }

    [Fact(DisplayName = "AT-M1-06 a non-GUID account id is refused with a 403 or 404 problem, never a 2xx or a 500")]
    public async Task NonGuidIdIsRefused()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await s.Client.SendAsync(HttpMethod.Get, AccountsContract.Accounts + "/pas-un-guid", company: s.Company);

        // {id:guid} does not match, so no endpoint is selected; T03's deny-by-default fallback policy then answers 403 for an
        // authenticated caller (observed in the T05 test-first run), the framework 404 otherwise. Open question for the lead.
        var status = response.StatusCode;
        Assert.True(status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"expected 403 or 404, got {(int)status}");
        using var problem = await Api.AssertProblemAsync(response, status);
        Assert.Equal(
            AuthContract.ProblemTypePrefix + (status == HttpStatusCode.NotFound ? "not-found" : "forbidden"),
            problem.RootElement.GetProperty("type").GetString());
    }

    /// <summary>The problem body without the per-request members (traceId, correlationId, instance).</summary>
    private static string Comparable(JsonElement problem)
    {
        var members = problem.EnumerateObject()
            .Where(p => p.Name is not ("traceId" or "correlationId" or "instance"))
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => p.Name + "=" + p.Value.GetRawText());
        return string.Join("|", members);
    }
}
