using System.Net;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// Lead decision 2 (2026-12-26, T05): one validation-error shape. The T04 audit read API's 400s carry <c>errors</c> in the
/// list form <c>[{ "field", "messageKey" }]</c> like the accounts API (instead of the T04 map form), one entry on
/// <c>page</c>, <c>pageSize</c> or <c>objectId</c> with the T04 field key. The problem-level type and key stay as pinned by
/// <see cref="AuditContract.Problems"/> (asserted by the unchanged T04 tests).
/// </summary>
public sealed class AuditReadApiErrorShapeTests
{
    private readonly PostgresFixture _db;

    public AuditReadApiErrorShapeTests(PostgresFixture db)
    {
        _db = db;
    }

    public static TheoryData<string, string, string> InvalidQueries()
    {
        var data = new TheoryData<string, string, string>();
        data.Add("?page=0", "page", "validation.page");
        data.Add("?pageSize=101", "pageSize", "validation.page_size");
        data.Add("?pageSize=0", "pageSize", "validation.page_size");
        data.Add("?objectId=" + new string('o', AuditContract.ObjectIdMax + 1), "objectId", "validation.object_id");
        data.Add("?objectId=a%00b", "objectId", "validation.object_id");
        return data;
    }

    [Theory(DisplayName = "T05 D-2 the audit read API returns its validation errors in the list form (page, pageSize, objectId)")]
    [MemberData(nameof(InvalidQueries))]
    public async Task AuditValidationErrorsUseTheListForm(string query, string field, string messageKey)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents + query, company: company);

        using var problem = await Api.AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(AuthContract.ProblemTypePrefix + "validation-failed", problem.RootElement.GetProperty("type").GetString());
        AccountsApi.AssertErrorList(problem.RootElement, new FieldError(field, messageKey));
    }
}
