using System.Text.Json;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary><c>GET /api/v1/connect/connections</c> (T06b brief item 1): company-scoped, paginated, no secret reference or settings.</summary>
public sealed class ConnectionListTests
{
    private readonly PostgresFixture _db;

    public ConnectionListTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 HTTP the connection list holds the active company's connections only, with exactly the contract fields")]
    public async Task ListIsCompanyScopedWithoutSecrets()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var enabled = await s.ConnectionAsync(displayName: "ERP Atlas");
        var disabled = await s.ConnectionAsync(enabled: false, displayName: "ERP Oasis");
        var foreign = await s.ConnectionAsync(companyId: companyB, displayName: "ERP de B");

        using var response = await s.Client.SendAsync(HttpMethod.Get, ConnectContract.Connections, company: s.Company);

        using var json = await Api.AssertOkJsonAsync(response);
        var root = json.RootElement;
        ConnectApi.AssertExactProperties(root, ConnectContract.ListFields);
        Assert.Equal(2, root.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, root.GetProperty("page").GetInt32());
        Assert.Equal(ConnectContract.DefaultPageSize, root.GetProperty("pageSize").GetInt32());
        var items = root.GetProperty("items").EnumerateArray().ToDictionary(ConnectApi.Id);
        Assert.Equal(new[] { enabled, disabled }.Order(), items.Keys.Order());
        Assert.All(items.Values, i => ConnectApi.AssertExactProperties(i, ConnectContract.ConnectionFields));
        Assert.Equal("ERP Atlas", items[enabled].GetProperty("displayName").GetString());
        Assert.Equal("mock", items[enabled].GetProperty("adapterType").GetString());
        Assert.Equal("mock-v1", items[enabled].GetProperty("adapterProfile").GetString());
        Assert.True(items[enabled].GetProperty("isEnabled").GetBoolean());
        Assert.False(items[disabled].GetProperty("isEnabled").GetBoolean());

        var text = root.GetRawText();
        Assert.DoesNotContain(foreign.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ALIAS_ERP_", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("synthetic-customers-v1", text, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-19 HTTP the connection list is paginated in a stable order")]
    public async Task ListIsPaginated()
    {
        await using var s = await ConnectSession.StartAsync(_db);

        // Equal display names: the order needs a tie-breaker.
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add(await s.ConnectionAsync());
        }

        var seen = new List<Guid>();
        foreach (var (page, count) in new[] { (1, 2), (2, 2), (3, 1), (4, 0) })
        {
            using var response = await s.Client.SendAsync(
                HttpMethod.Get, $"{ConnectContract.Connections}?page={page}&pageSize=2", company: s.Company);
            using var json = await Api.AssertOkJsonAsync(response);
            Assert.Equal(page, json.RootElement.GetProperty("page").GetInt32());
            Assert.Equal(2, json.RootElement.GetProperty("pageSize").GetInt32());
            Assert.Equal(5, json.RootElement.GetProperty("totalCount").GetInt32());
            var items = json.RootElement.GetProperty("items").EnumerateArray().Select(ConnectApi.Id).ToList();
            Assert.Equal(count, items.Count);
            seen.AddRange(items);
        }

        Assert.Equal(ids.Order(), seen.Order());
    }

    [Fact(DisplayName = "AT-M1-19 HTTP the connection list is ordered by display name, then id, across pages")]
    public async Task ListIsOrderedByDisplayNameThenId()
    {
        await using var s = await ConnectSession.StartAsync(_db);

        // Created out of order; three share a name. The names sort the same way under every collation.
        var last = await s.ConnectionAsync(displayName: "ERP Zagora");
        var ties = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            ties.Add(await s.ConnectionAsync(displayName: "ERP Meknes"));
        }

        var first = await s.ConnectionAsync(displayName: "ERP Agadir");

        // The text form of a UUID sorts like PostgreSQL's uuid type.
        var expected = new List<Guid>();
        expected.Add(first);
        expected.AddRange(ties.OrderBy(id => id.ToString("N"), StringComparer.Ordinal));
        expected.Add(last);

        var seen = new List<Guid>();
        foreach (var page in new[] { 1, 2, 3 })
        {
            using var response = await s.Client.SendAsync(
                HttpMethod.Get, $"{ConnectContract.Connections}?page={page}&pageSize=2", company: s.Company);
            using var json = await Api.AssertOkJsonAsync(response);
            seen.AddRange(json.RootElement.GetProperty("items").EnumerateArray().Select(ConnectApi.Id));
        }

        Assert.Equal(expected, seen);
    }

    [Fact(DisplayName = "AT-M1-19 HTTP the connection list returns the default page size when none is given")]
    public async Task DefaultPageSizeApplies()
    {
        await using var s = await ConnectSession.StartAsync(_db);
        for (var i = 0; i <= ConnectContract.DefaultPageSize; i++)
        {
            await s.ConnectionAsync();
        }

        using var response = await s.Client.SendAsync(HttpMethod.Get, ConnectContract.Connections, company: s.Company);

        using var json = await Api.AssertOkJsonAsync(response);
        Assert.Equal(ConnectContract.DefaultPageSize, json.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(ConnectContract.DefaultPageSize, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(ConnectContract.DefaultPageSize + 1, json.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Theory(DisplayName = "AT-M1-19 HTTP an out-of-range page or pageSize of the connection list is 400 validation-failed in the list form")]
    [InlineData("?pageSize=101", "pageSize", ConnectContract.Keys.PageSize)]
    [InlineData("?pageSize=0", "pageSize", ConnectContract.Keys.PageSize)]
    [InlineData("?page=0", "page", ConnectContract.Keys.Page)]
    public async Task InvalidPagingIs400(string query, string field, string messageKey)
    {
        await using var s = await ConnectSession.StartAsync(_db);

        using var response = await s.Client.SendAsync(HttpMethod.Get, ConnectContract.Connections + query, company: s.Company);

        await ConnectApi.AssertFieldErrorAsync(response, field, messageKey);
    }
}
