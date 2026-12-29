using System.Globalization;
using System.Net;
using System.Text.Json;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-18 (audit API part, ADR-0006 "Audit access", ADR-0008 pagination, T04 item 9): <c>GET /api/v1/core/audit-events</c>
/// requires <c>core.audit.read</c> in the active company, returns only that company's events (no tenant-level events in
/// M1), scopes the view with a transaction-local setting, audits every read, and validates paging. Seeded events are dated
/// 2099 so that they always sort before the rows written by the reads themselves (<c>occurred_at desc</c>).
/// </summary>
public sealed class AuditReadApiTests
{
    private static readonly DateTimeOffset Future = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly string[] ResponseFields = { "items", "page", "pageSize", "totalCount" };

    private readonly PostgresFixture _db;

    public AuditReadApiTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-02 the T04 endpoints are mapped and audit-events requires the core.audit.read permission policy")]
    public async Task T04EndpointsAreMappedWithPolicy()
    {
        await using var host = new CrmHost(_db.App());
        var endpoints = EndpointAuthorizationTests.ApiEndpoints(host.Services);
        var mapped = endpoints.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);

        Assert.All(AuditContract.Endpoints, endpoint => Assert.Contains(endpoint, mapped));
        var auditEvents = Assert.Single(endpoints, e => e.Key == "GET " + AuditContract.AuditEvents);
        var policies = auditEvents.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).ToList();
        Assert.Contains(AuditContract.AuditReadPermission, policies);
    }

    [Fact(DisplayName = "AT-M1-18 the audit API returns only the active company's events for the same objectId (no other company, no tenant-level events)")]
    public async Task ReturnsOnlyTheActiveCompanysEvents()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (companyA, auditor), (companyB, auditor));
        var objectId = "t04-iso-" + Guid.CreateVersion7().ToString("N");
        var a1 = await AuditData.AuditEventAsync(_db.App(), companyA, objectId, Future.AddMinutes(1));
        var a2 = await AuditData.AuditEventAsync(_db.App(), companyA, objectId, Future.AddMinutes(2));
        var b1 = await AuditData.AuditEventAsync(_db.App(), companyB, objectId, Future.AddMinutes(3));
        var tenant = await AuditData.AuditEventAsync(_db.App(), null, objectId, Future.AddMinutes(4));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        var inA = await ItemIdsAsync(client, companyA, $"?objectId={objectId}&pageSize=100");
        var inB = await ItemIdsAsync(client, companyB, $"?objectId={objectId}&pageSize=100");
        var allA = await ItemIdsAsync(client, companyA, "?pageSize=100");

        Assert.Equal(new[] { a2, a1 }, inA.Where(id => id == a1 || id == a2 || id == b1 || id == tenant));
        Assert.Equal(new[] { b1 }, inB.Where(id => id == a1 || id == a2 || id == b1 || id == tenant));
        Assert.DoesNotContain(b1, allA);
        Assert.DoesNotContain(tenant, allA);
        var companies = await AuditData.CompaniesOfAsync(_db.Admin(), inA.Concat(allA).Distinct().ToList());
        Assert.All(companies.Values, c => Assert.Equal(companyA, c));
        Assert.All(await AuditData.CompaniesOfAsync(_db.Admin(), inB), c => Assert.Equal(companyB, c.Value));
    }

    [Fact(DisplayName = "AT-M1-18 audit API response shape: exact item fields without clientIp, changes as a JSON object, UTC occurredAt, order occurred_at desc then id desc, pagination")]
    public async Task ResponseShapeOrderAndPagination()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));
        var objectId = "t04-shape-" + Guid.CreateVersion7().ToString("N");
        var first = await AuditData.AuditEventAsync(_db.App(), company, objectId, Future.AddSeconds(1));
        var tieIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() }
            .OrderByDescending(id => id.ToString("N"), StringComparer.Ordinal)
            .ToArray();
        await AuditData.AuditEventAsync(_db.App(), company, objectId, Future.AddSeconds(2), tieIds[1]);
        await AuditData.AuditEventAsync(
            _db.App(),
            company,
            objectId,
            Future.AddSeconds(2),
            tieIds[0],
            changesJson: """{"name":{"before":"Atlas","after":"Atlas Démo"}}""",
            clientIp: "10.96.1.0");
        var last = await AuditData.AuditEventAsync(_db.App(), company, objectId, Future.AddSeconds(3));
        var expectedOrder = new[] { last, tieIds[0], tieIds[1], first };
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var all = await GetOkAsync(client, company, $"?objectId={objectId}&page=1&pageSize=100");
        using var page1 = await GetOkAsync(client, company, $"?objectId={objectId}&page=1&pageSize=2");
        using var page2 = await GetOkAsync(client, company, $"?objectId={objectId}&page=2&pageSize=2");

        var root = all.RootElement;
        Assert.Equal(ResponseFields, root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(1, root.GetProperty("page").GetInt32());
        Assert.Equal(100, root.GetProperty("pageSize").GetInt32());
        var items = root.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(expectedOrder, items.Select(Id).Where(expectedOrder.Contains));
        foreach (var item in items)
        {
            Assert.Equal(AuditContract.AuditItemFields.Order(StringComparer.Ordinal), item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.True(item.GetProperty("changes").ValueKind is JsonValueKind.Object or JsonValueKind.Null, "changes is neither an object nor null");
            var occurredAt = DateTimeOffset.Parse(item.GetProperty("occurredAt").GetString()!, CultureInfo.InvariantCulture);
            Assert.Equal(TimeSpan.Zero, occurredAt.Offset);
        }

        var withChanges = items.Single(i => Id(i) == tieIds[0]);
        Assert.Equal("Atlas Démo", withChanges.GetProperty("changes").GetProperty("name").GetProperty("after").GetString());
        Assert.Equal(AuditData.SeededAction, withChanges.GetProperty("action").GetString());
        Assert.Equal(objectId, withChanges.GetProperty("objectId").GetString());
        Assert.Equal("success", withChanges.GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, withChanges.GetProperty("actorId").ValueKind);
        Assert.DoesNotContain("10.96.1.0", root.GetRawText(), StringComparison.Ordinal);

        Assert.Equal(new[] { last, tieIds[0] }, page1.RootElement.GetProperty("items").EnumerateArray().Select(Id));
        Assert.Equal(new[] { tieIds[1], first }, page2.RootElement.GetProperty("items").EnumerateArray().Select(Id));
        Assert.Equal(2, page2.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(2, page2.RootElement.GetProperty("pageSize").GetInt32());

        // The reads' own core.audit.read rows (object = the filter) may or may not be counted by the request that writes them.
        Assert.InRange(root.GetProperty("totalCount").GetInt32(), 4, 5);
        Assert.InRange(page2.RootElement.GetProperty("totalCount").GetInt32(), 6, 7);
    }

    [Fact(DisplayName = "AT-M1-18 a user without core.audit.read in the active company gets 403 and one denial row naming the permission")]
    public async Task WithoutPermissionIs403AndAudited()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, reader));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: company);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);
        var denial = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuthorizationDeniedAction, user.Id, company));
        Assert.Equal(AuditOutcomes.Denied, denial.Outcome);
        Assert.Equal(AuditContract.AuditReadPermission, denial.ObjectId);
        Assert.Empty(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuditReadAction, user.Id));
    }

    [Fact(DisplayName = "AT-M1-18 a user with core.audit.read in B but not in A gets 403 with active company A and 200 with active company B")]
    public async Task PermissionInAnotherCompanyDoesNotCount()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (companyA, reader), (companyB, auditor));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using (var inA = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: companyA))
        {
            using var problem = await Api.AssertProblemAsync(inA, AuthContract.Problems.Forbidden);
        }

        using (var inB = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: companyB))
        {
            using var ok = await Api.AssertOkJsonAsync(inB);
        }

        var denial = Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuthorizationDeniedAction, user.Id, companyA));
        Assert.Equal(AuditContract.AuditReadPermission, denial.ObjectId);
    }

    [Fact(DisplayName = "AT-M1-18 without an active company the audit API returns 403")]
    public async Task WithoutActiveCompanyIs403()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Forbidden);

        // Positive control: the same user reads with the header.
        using var ok = await GetOkAsync(client, company, string.Empty);
    }

    [Fact(DisplayName = "AT-M1-18 without a session the audit API returns 401 problem details")]
    public async Task WithoutSessionIs401()
    {
        var company = await TestData.CompanyAsync(_db.App());
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();

        using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents, company: company);

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.Unauthenticated);
    }

    [Fact(DisplayName = "AT-M1-18 each audit read writes one core.audit.read success row with the objectId filter as object")]
    public async Task EachReadIsAudited()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));
        var objectId = "t04-read-" + Guid.CreateVersion7().ToString("N");
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.LoginOkAsync(user);

        using (var first = await GetOkAsync(client, company, $"?objectId={objectId}"))
        {
            Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuditReadAction, user.Id, company, objectId));
        }

        using (var second = await GetOkAsync(client, company, $"?objectId={objectId}"))
        {
            Assert.Equal(2, (await AuditData.RowsAsync(_db.Admin(), AuditContract.AuditReadAction, user.Id, company, objectId)).Count);
        }

        using (var unfiltered = await GetOkAsync(client, company, string.Empty))
        {
            var rows = await AuditData.RowsAsync(_db.Admin(), AuditContract.AuditReadAction, user.Id, company);
            Assert.Equal(3, rows.Count);
            Assert.Single(rows, r => r.ObjectId is null);
            Assert.All(rows, r => Assert.Equal(AuditOutcomes.Success, r.Outcome));
            Assert.All(rows, r => Assert.Equal(user.UserName, r.ActorDisplay));
        }
    }

    [Fact(DisplayName = "AT-M1-18 after an audit read no pooled connection keeps app.company_id (transaction-local SET LOCAL scoping)")]
    public async Task NoPooledConnectionKeepsTheCompanySetting()
    {
        // The smallest pool a host accepts: 2 x MaxConcurrent + 10. Every connection of it is checked below.
        const int poolSize = 14;
        var ct = TestContext.Current.CancellationToken;
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));

        // Pooled, and Npgsql does not reset session state on return, so a session-level SET would survive in the pool.
        var pooled = new NpgsqlConnectionStringBuilder(_db.App()) { Pooling = true, MaxPoolSize = poolSize, NoResetOnClose = true }.ConnectionString;
        var limits = new Dictionary<string, string>(StringComparer.Ordinal);
        limits.Add("Connect:SyncRuns:MaxConcurrent", "2");
        limits.Add("Connect:SyncRuns:MaxConcurrentPerCompany", "1");
        await using var host = new CrmHost(pooled, settings: limits);
        using var client = host.NewClient();
        await client.LoginOkAsync(user);
        var dataSource = host.Services.GetRequiredService<NpgsqlDataSource>();

        // Control: a session-level value left on a pooled connection is seen by the drain.
        await using (var leak = await dataSource.OpenConnectionAsync(ct))
        {
            await using var set = new NpgsqlCommand("SELECT set_config('app.company_id', @company, false)", leak);
            set.Parameters.AddWithValue("company", company.ToString("D"));
            await set.ExecuteScalarAsync(ct);
        }

        var before = await DrainCompanySettingsAsync(dataSource, poolSize, clear: true);
        Assert.Contains(before, c => c.Value == company.ToString("D"));
        Assert.Equal(poolSize, before.Select(c => c.Backend).Distinct().Count());

        using (var read = await GetOkAsync(client, company, "?pageSize=1"))
        {
            Assert.Single(await AuditData.RowsAsync(_db.Admin(), AuditContract.AuditReadAction, user.Id, company));
        }

        // The pool was full before the read, so the read used one of these connections; the same ones are all checked.
        var after = await DrainCompanySettingsAsync(dataSource, poolSize, clear: false);
        Assert.Equal(before.Select(c => c.Backend).Order(), after.Select(c => c.Backend).Order());
        Assert.All(after, c => Assert.True(string.IsNullOrEmpty(c.Value), $"a pooled connection kept app.company_id = '{c.Value}'"));
    }

    [Theory(DisplayName = "AT-M1-18 pageSize outside 1..100 returns 400 validation-failed with messageKey validation.page_size")]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("-1")]
    public async Task PageSizeOutOfRangeIs400(string pageSize)
    {
        var (host, client, company) = await AuditorAsync();
        await using (host)
        using (client)
        {
            using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents + "?pageSize=" + pageSize, company: company);

            using var problem = await Api.AssertProblemAsync(response, AuditContract.Problems.PageSizeInvalid);
        }
    }

    [Theory(DisplayName = "AT-M1-18 pageSize 1 and 100 are accepted and echoed")]
    [InlineData(AuditContract.PageSizeMin)]
    [InlineData(AuditContract.PageSizeMax)]
    public async Task PageSizeBoundsAreAccepted(int pageSize)
    {
        var (host, client, company) = await AuditorAsync();
        await using (host)
        using (client)
        {
            using var json = await GetOkAsync(client, company, "?pageSize=" + pageSize.ToString(CultureInfo.InvariantCulture));

            Assert.Equal(pageSize, json.RootElement.GetProperty("pageSize").GetInt32());
            Assert.True(json.RootElement.GetProperty("items").GetArrayLength() <= pageSize);
        }
    }

    [Fact(DisplayName = "AT-M1-18 page below 1 returns 400 validation-failed with messageKey validation.page")]
    public async Task PageBelowOneIs400()
    {
        var (host, client, company) = await AuditorAsync();
        await using (host)
        using (client)
        {
            using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents + "?page=0", company: company);

            using var problem = await Api.AssertProblemAsync(response, AuditContract.Problems.PageInvalid);
        }
    }

    [Fact(DisplayName = "AT-M1-18 an objectId longer than 100 characters returns 400 validation-failed with messageKey validation.object_id")]
    public async Task ObjectIdTooLongIs400()
    {
        var (host, client, company) = await AuditorAsync();
        await using (host)
        using (client)
        {
            using var atLimit = await client.SendAsync(
                HttpMethod.Get,
                AuditContract.AuditEvents + "?objectId=" + new string('o', AuditContract.ObjectIdMax),
                company: company);
            using var overLimit = await client.SendAsync(
                HttpMethod.Get,
                AuditContract.AuditEvents + "?objectId=" + new string('o', AuditContract.ObjectIdMax + 1),
                company: company);

            using var ok = await Api.AssertOkJsonAsync(atLimit);
            using var problem = await Api.AssertProblemAsync(overLimit, AuditContract.Problems.ObjectIdInvalid);
        }
    }

    [Fact(DisplayName = "AT-M1-18 a non-numeric pageSize returns a 400 problem")]
    public async Task NonNumericPageSizeIs400()
    {
        var (host, client, company) = await AuditorAsync();
        await using (host)
        using (client)
        {
            using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents + "?pageSize=abc", company: company);

            using var problem = await Api.AssertProblemAsync(response, HttpStatusCode.BadRequest);
        }
    }

    private async Task<(CrmHost Host, ApiClient Client, Guid Company)> AuditorAsync()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var auditor = await AuthData.RoleAsync(_db.App(), AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(_db.App(), (company, auditor));
        var host = new CrmHost(_db.App());
        var client = host.NewClient();
        await client.LoginOkAsync(user);
        return (host, client, company);
    }

    private static async Task<JsonDocument> GetOkAsync(ApiClient client, Guid company, string query)
    {
        using var response = await client.SendAsync(HttpMethod.Get, AuditContract.AuditEvents + query, company: company);
        return await Api.AssertOkJsonAsync(response);
    }

    private static async Task<List<Guid>> ItemIdsAsync(ApiClient client, Guid company, string query)
    {
        using var json = await GetOkAsync(client, company, query);
        return json.RootElement.GetProperty("items").EnumerateArray().Select(Id).ToList();
    }

    private static Guid Id(JsonElement item) => item.GetProperty("id").GetGuid();

    /// <summary>
    /// Opens every connection the pool can hold at once (so every idle pooled connection is among them), reads
    /// <c>current_setting('app.company_id', true)</c> on each and optionally clears it at session level.
    /// </summary>
    private static async Task<List<(int Backend, string? Value)>> DrainCompanySettingsAsync(NpgsqlDataSource dataSource, int poolSize, bool clear)
    {
        var ct = TestContext.Current.CancellationToken;
        var connections = new List<NpgsqlConnection>();
        var values = new List<(int Backend, string? Value)>();
        try
        {
            for (var i = 0; i < poolSize; i++)
            {
                connections.Add(await dataSource.OpenConnectionAsync(ct));
            }

            foreach (var connection in connections)
            {
                await using var read = new NpgsqlCommand("SELECT current_setting('app.company_id', true)", connection);
                var value = await read.ExecuteScalarAsync(ct);
                values.Add((connection.ProcessID, value as string));
                if (clear)
                {
                    await using var reset = new NpgsqlCommand("SELECT set_config('app.company_id', '', false)", connection);
                    await reset.ExecuteScalarAsync(ct);
                }
            }
        }
        finally
        {
            foreach (var connection in connections)
            {
                await connection.DisposeAsync();
            }
        }

        return values;
    }
}
