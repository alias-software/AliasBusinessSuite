using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-18 (audit API, security review round 2 F-07): the <c>objectId</c> filter refuses control (Unicode Cc, including
/// U+0000), format (Cf: zero-width, bidirectional overrides, BOM, soft hyphen) and line or paragraph separator (Zl
/// U+2028, Zp U+2029, round 3) characters with 400
/// <c>validation-failed</c> / <c>validation.object_id</c>, and no <c>core.audit.read</c> row is written; ordinary non-ASCII
/// text is accepted.
/// </summary>
public sealed class AuditReadApiObjectIdTests
{
    private readonly PostgresFixture _db;

    public AuditReadApiObjectIdTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-18 F-07 an objectId with a control or format character returns 400 validation.object_id and writes no read row")]
    [InlineData("a%00b")]
    [InlineData("a%07b")]
    [InlineData("a%0Ab")]
    [InlineData("a%7Fb")]
    [InlineData("a%C2%85b")]
    [InlineData("a%E2%80%8Bb")]
    [InlineData("a%E2%80%AEb")]
    [InlineData("a%EF%BB%BFb")]
    [InlineData("a%C2%ADb")]
    [InlineData("a%E2%80%A8b")]
    [InlineData("a%E2%80%A9b")]
    public async Task ControlOrFormatCharacterIs400(string encodedObjectId)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents + "?objectId=" + encodedObjectId, company: company);

        using var problem = await Api.AssertProblemAsync(response, AuditContract.Problems.ObjectIdInvalid);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuditReadAction, user.Id));
    }

    [Theory(DisplayName = "AT-M1-18 F-07 an objectId with ordinary non-ASCII text (Arabic, accents, emoji) is accepted")]
    [InlineData("%D8%AD%D8%B3%D8%A7%D8%A8-1")]
    [InlineData("soci%C3%A9t%C3%A9-1")]
    [InlineData("q%F0%9F%98%80")]
    public async Task OrdinaryTextIsAccepted(string encodedObjectId)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents + "?objectId=" + encodedObjectId, company: company);

        using var ok = await Api.AssertOkJsonAsync(response);
        Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuditReadAction, user.Id));
    }
}
