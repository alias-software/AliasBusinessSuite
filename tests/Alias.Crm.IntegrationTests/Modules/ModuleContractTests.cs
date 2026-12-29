using System.Net;
using System.Text;
using System.Text.Json;
using Alias.Core.Audit;
using Alias.Core.Identity;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Modules;

/// <summary>What <see cref="ModuleContractTests"/> needs to know about one CRM object.</summary>
/// <param name="Route">Collection route, e.g. <c>/api/v1/crm/accounts</c>; one object is <c>Route/{id}</c>.</param>
/// <param name="ReadPermission">Permission of the list and of one object.</param>
/// <param name="CreatePermission">Permission of the create.</param>
/// <param name="CreatedAction">Audit action of the create.</param>
/// <param name="ObjectType">Audit object type.</param>
/// <param name="PersonalValues">Every value of <paramref name="NewBody"/> that is personal data: it must not reach the audit trail.</param>
/// <param name="NewBody">A valid create body for a company of the test; may insert the parents it needs.</param>
/// <param name="SeedAsync">Inserts one object in a company with SQL and returns its id.</param>
/// <param name="CountAsync">Objects of a company.</param>
/// <remarks>The delegates get the runtime role's connection string first.</remarks>
public sealed record ModuleDescriptor(
    string Route,
    string ReadPermission,
    string CreatePermission,
    string CreatedAction,
    string ObjectType,
    IReadOnlyList<string> PersonalValues,
    Func<string, Guid, Task<Dictionary<string, object?>>> NewBody,
    Func<string, Guid, Task<Guid>> SeedAsync,
    Func<string, Guid, Task<long>> CountAsync);

/// <summary>
/// What every CRM object owes to its company, its permissions, its idempotency keys and the audit trail. A module derives one
/// class and gives its <see cref="ModuleDescriptor"/>; its own tests cover only its own rules.
/// </summary>
public abstract class ModuleContractTests
{
    private readonly PostgresFixture _db;

    private readonly ModuleDescriptor _module;

    protected ModuleContractTests(PostgresFixture db, ModuleDescriptor module)
    {
        _db = db;
        _module = module;
    }

    [Fact(DisplayName = "module contract: another company's id gets the same 404 as an unknown id")]
    public async Task ForeignIdIsNotFound()
    {
        await using var s = await SignInAsync(_module.ReadPermission);
        var foreign = await _module.SeedAsync(_db.App(), await TestData.CompanyAsync(_db.App()));

        using var foreignResponse = await GetAsync(s, foreign);
        using var unknownResponse = await GetAsync(s, Guid.CreateVersion7());

        using var foreignProblem = await Api.AssertProblemAsync(foreignResponse, AuthContract.Problems.NotFound);
        using var unknownProblem = await Api.AssertProblemAsync(unknownResponse, AuthContract.Problems.NotFound);
        Assert.Equal(WithoutTrace(unknownProblem), WithoutTrace(foreignProblem));
    }

    [Fact(DisplayName = "module contract: the list holds the active company's objects only, and counts only them")]
    public async Task ListIsIsolated()
    {
        await using var s = await SignInAsync(_module.ReadPermission);
        await _module.SeedAsync(_db.App(), await TestData.CompanyAsync(_db.App()));
        var own = await _module.SeedAsync(_db.App(), s.Company);

        using var response = await s.Client.SendAsync(HttpMethod.Get, _module.Route + "?pageSize=100", company: s.Company);

        using var page = await Api.AssertOkJsonAsync(response);
        Assert.Equal(own, Assert.Single(page.RootElement.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(1, page.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact(DisplayName = "module contract: a company in the body is ignored, the object belongs to the active company")]
    public async Task BodyCompanyIsIgnored()
    {
        await using var s = await SignInAsync(_module.CreatePermission);
        var other = await TestData.CompanyAsync(_db.App());
        var body = await _module.NewBody(_db.App(), s.Company);
        body["companyId"] = other;

        using var response = await CreateAsync(s, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(1, await _module.CountAsync(_db.App(), s.Company));
        Assert.Equal(0, await _module.CountAsync(_db.App(), other));
    }

    [Fact(DisplayName = "module contract: a company the user is not a member of is refused with one audited denial")]
    public async Task OtherCompanyIsRefused()
    {
        await using var s = await SignInAsync(_module.ReadPermission, _module.CreatePermission);
        var other = await TestData.CompanyAsync(_db.App());
        var body = await _module.NewBody(_db.App(), other);

        using var response = await CreateAsync(s, body, company: other);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.CompanyDenied);
        Assert.Equal(0, await _module.CountAsync(_db.App(), other));
        Assert.Equal(1, await AuthData.AuditCountAsync(_db.Admin(), s.User.Id, other, AuditOutcomes.Denied));
    }

    [Fact(DisplayName = "module contract: a create without the permission is 403, writes nothing and one denial naming the permission")]
    public async Task CreateNeedsItsPermission()
    {
        await using var s = await SignInAsync(_module.ReadPermission);

        using var response = await CreateAsync(s, await _module.NewBody(_db.App(), s.Company));

        await AssertDeniedAsync(s, response, _module.CreatePermission);
        Assert.Equal(0, await _module.CountAsync(_db.App(), s.Company));
    }

    [Theory(DisplayName = "module contract: a read without the permission is 403 with one denial naming the permission")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadNeedsItsPermission(bool list)
    {
        await using var s = await SignInAsync(CorePermissions.AuditRead);
        var own = await _module.SeedAsync(_db.App(), s.Company);

        using var response = list
            ? await s.Client.SendAsync(HttpMethod.Get, _module.Route, company: s.Company)
            : await GetAsync(s, own);

        await AssertDeniedAsync(s, response, _module.ReadPermission);
    }

    [Fact(DisplayName = "module contract: the same key and body returns the first response again, with one object and one event")]
    public async Task ReplayCreatesOnce()
    {
        await using var s = await SignInAsync(_module.CreatePermission);
        var key = AccountsApi.NewKey();
        var body = await _module.NewBody(_db.App(), s.Company);

        using var first = await CreateAsync(s, body, key);
        using var second = await CreateAsync(s, body, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        Assert.Equal(await TextAsync(first), await TextAsync(second));
        Assert.Equal(1, await _module.CountAsync(_db.App(), s.Company));
        Assert.Single(await CreatedEventsAsync(s));
    }

    [Fact(DisplayName = "module contract: the same key with another body is 422 and writes nothing")]
    public async Task ReusedKeyIsRefused()
    {
        await using var s = await SignInAsync(_module.CreatePermission);
        var key = AccountsApi.NewKey();
        var body = await _module.NewBody(_db.App(), s.Company);
        using var first = await CreateAsync(s, body, key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        body["unknownMember"] = "changes the fingerprint";

        using var second = await CreateAsync(s, body, key);

        using var problem = await Api.AssertProblemAsync(second, AccountsContract.Problems.IdempotencyKeyReused);
        Assert.Equal(1, await _module.CountAsync(_db.App(), s.Company));
        Assert.Single(await CreatedEventsAsync(s));
    }

    [Fact(DisplayName = "module contract: a create writes one event with its actor and object, and no personal value")]
    public async Task CreateIsAuditedWithoutPersonalValues()
    {
        await using var s = await SignInAsync(_module.CreatePermission);
        var body = await _module.NewBody(_db.App(), s.Company);
        var sent = JsonSerializer.Serialize(body);
        using var expected = JsonDocument.Parse(sent);
        Assert.All(_module.PersonalValues, value => Assert.Contains(Strings(expected.RootElement), text => text == value));

        using var response = await CreateAsync(s, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var created = JsonDocument.Parse(await TextAsync(response));
        var row = Assert.Single(await CreatedEventsAsync(s));
        Assert.Equal(s.User.Id, row.ActorId);
        Assert.Equal(_module.ObjectType, row.ObjectType);
        Assert.Equal(created.RootElement.GetProperty("id").GetGuid().ToString("D"), row.ObjectId);
        Assert.NotNull(row.Changes);
        using var changes = JsonDocument.Parse(row.Changes);
        Assert.All(_module.PersonalValues, value => Assert.DoesNotContain(Strings(changes.RootElement), text => text.Contains(value, StringComparison.Ordinal)));
    }

    private static Task<string> TextAsync(HttpResponseMessage response) =>
        response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    /// <summary>The problem without its trace id, which differs in every response.</summary>
    private static string WithoutTrace(JsonDocument problem) =>
        string.Join('\n', problem.RootElement.EnumerateObject().Where(static p => p.Name != "traceId").Select(static p => p.ToString()));

    /// <summary>Every string value of a document, decoded.</summary>
    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => [element.GetString()!],
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        JsonValueKind.Object => element.EnumerateObject().SelectMany(static p => Strings(p.Value)),
        _ => [],
    };

    private async Task AssertDeniedAsync(ApiSession session, HttpResponseMessage response, string permission)
    {
        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);
        var denial = Assert.Single(await AuditData.RowsAsync(
            _db.Admin(), AuditContract.AuthorizationDeniedAction, session.User.Id, session.Company));
        Assert.Equal(AuditOutcomes.Denied, denial.Outcome);
        Assert.Equal(permission, denial.ObjectId);
    }

    private Task<List<AuditRow>> CreatedEventsAsync(ApiSession session) =>
        AuditData.RowsAsync(_db.Admin(), _module.CreatedAction, companyId: session.Company, outcome: AuditOutcomes.Success);

    private Task<HttpResponseMessage> GetAsync(ApiSession session, Guid id) =>
        session.Client.SendAsync(HttpMethod.Get, _module.Route + "/" + id.ToString("D"), company: session.Company);

    private Task<HttpResponseMessage> CreateAsync(
        ApiSession session,
        Dictionary<string, object?> body,
        string? idempotencyKey = null,
        Guid? company = null)
    {
        var headers = new List<KeyValuePair<string, string>>();
        if (idempotencyKey is not null)
        {
            headers.Add(new KeyValuePair<string, string>(AccountsContract.IdempotencyHeader, idempotencyKey));
        }

        return session.Client.SendContentAsync(
            HttpMethod.Post,
            _module.Route,
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
            company ?? session.Company,
            headers: headers);
    }

    /// <summary>A new company with a signed-in user whose role has exactly these permissions.</summary>
    private Task<ApiSession> SignInAsync(params string[] permissions) => ApiSession.StartAsync(_db, permissions);
}
