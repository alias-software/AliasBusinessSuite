using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-18 (audit API, ADR-0008): defaults pinned in <see cref="T04Contract"/> by the backend in T04 — without
/// <c>page</c> and <c>pageSize</c> the first page of <see cref="T04Contract.DefaultPageSize"/> items is returned.
/// </summary>
public sealed class AuditReadApiDefaultsTests
{
    private readonly PostgresFixture _db;

    public AuditReadApiDefaultsTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-18 without page and pageSize the audit API returns page 1 with the default page size")]
    public async Task DefaultsAreEchoed()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), T04Contract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var response = await client.SendAsync(HttpMethod.Get, T04Contract.AuditEvents, company: company);
        using var json = await Api.AssertOkJsonAsync(response);

        Assert.Equal(1, json.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(T04Contract.DefaultPageSize, json.RootElement.GetProperty("pageSize").GetInt32());
        Assert.True(json.RootElement.GetProperty("items").GetArrayLength() <= T04Contract.DefaultPageSize);
    }
}
