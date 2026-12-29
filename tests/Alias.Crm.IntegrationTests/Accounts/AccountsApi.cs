using System.Net;
using System.Text;
using System.Text.Json;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>One expected field error of a <c>validation-failed</c> problem (list form); <c>Param</c>/<c>Value</c> optional.</summary>
internal sealed record FieldError(string Field, string MessageKey, string? Param = null, int? Value = null);

/// <summary>One row of <c>core.idempotency_records</c>, read on the administrator connection.</summary>
internal sealed record IdempotencyRow(
    Guid CompanyId,
    Guid PrincipalId,
    string Operation,
    string Key,
    int FingerprintLength,
    int? Status,
    string? Headers,
    string? Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);

/// <summary>One row of <c>crm.accounts</c>.</summary>
internal sealed record AccountRow(
    Guid Id,
    Guid CompanyId,
    string Name,
    string? Code,
    string? Ice,
    string? Email,
    string? Phone,
    string? City,
    string CountryCode,
    string Source,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy,
    DateTimeOffset UpdatedAt,
    Guid? UpdatedBy,
    int NameCodePoints);

/// <summary>A started host, a signed-in client with its antiforgery token, the user and the active company.</summary>
internal sealed class ApiSession : IAsyncDisposable
{
    public ApiSession(CrmHost host, ApiClient client, TestUser user, Guid company)
    {
        Host = host;
        Client = client;
        User = user;
        Company = company;
    }

    public CrmHost Host { get; }

    public ApiClient Client { get; }

    public TestUser User { get; }

    public Guid Company { get; }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Host.DisposeAsync();
    }
}

/// <summary>Synthetic data, requests and assertions shared by the T05 tests. SQL text is always a literal.</summary>
internal static class AccountsApi
{
    /// <summary>U+20000 (CJK Extension B): one code point, two UTF-16 units (T06a R4-L1, lead decision 5).</summary>
    public const string Astral = "\U00020000";

    /// <summary>One emoji: one code point, two UTF-16 units.</summary>
    public const string Emoji = "\U0001F600";

    public static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    /// <summary>A role with the SalesRep permissions (read + create).</summary>
    public static Task<Guid> SalesRepRoleAsync(string app) =>
        AuthData.RoleAsync(app, AccountsContract.ReadPermission, AccountsContract.CreatePermission);

    public static Task<Guid> ReadOnlyRoleAsync(string app) => AuthData.RoleAsync(app, AccountsContract.ReadPermission);

    /// <summary>A fresh company, a SalesRep in it, a host and a signed-in client (antiforgery token fetched).</summary>
    public static async Task<ApiSession> SalesRepAsync(
        PostgresFixture db,
        Action<IServiceCollection>? testServices = null,
        IReadOnlyDictionary<string, string>? settings = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        var company = await TestData.CompanyAsync(db.App());
        var role = await SalesRepRoleAsync(db.App());
        var user = await AuthData.UserAsync(db.App(), (company, role));
        var host = new CrmHost(db.App(), testServices, settings);
        var client = host.NewClient();
        await client.StartSessionAsync(user);
        return new ApiSession(host, client, user, company);
    }

    /// <summary>A valid create body with a unique name and the given extra members.</summary>
    public static Dictionary<string, object?> Body(string? name = null)
    {
        var body = new Dictionary<string, object?>(StringComparer.Ordinal);
        body["name"] = name ?? "Compte T05 " + Guid.NewGuid().ToString("N")[..10];
        return body;
    }

    public static Dictionary<string, object?> With(this Dictionary<string, object?> body, string member, object? value)
    {
        ArgumentNullException.ThrowIfNull(body);
        body[member] = value;
        return body;
    }

    /// <summary><c>POST /crm/accounts</c> with a JSON body serialised from <paramref name="body"/>.</summary>
    public static Task<HttpResponseMessage> CreateAsync(
        ApiClient client,
        Guid? company,
        object body,
        string? idempotencyKey = null,
        bool antiforgery = true,
        IReadOnlyList<KeyValuePair<string, string>>? headers = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        return CreateRawAsync(client, company, JsonSerializer.Serialize(body), idempotencyKey, antiforgery, headers);
    }

    /// <summary><c>POST /crm/accounts</c> with an exact JSON text.</summary>
    public static Task<HttpResponseMessage> CreateRawAsync(
        ApiClient client,
        Guid? company,
        string json,
        string? idempotencyKey = null,
        bool antiforgery = true,
        IReadOnlyList<KeyValuePair<string, string>>? headers = null,
        string mediaType = "application/json")
    {
        ArgumentNullException.ThrowIfNull(client);
        var all = new List<KeyValuePair<string, string>>(headers ?? Array.Empty<KeyValuePair<string, string>>());
        if (idempotencyKey is not null)
        {
            all.Add(new KeyValuePair<string, string>(AccountsContract.IdempotencyHeader, idempotencyKey));
        }

        return client.SendContentAsync(
            HttpMethod.Post,
            AccountsContract.Accounts,
            new StringContent(json, Encoding.UTF8, mediaType),
            company,
            antiforgery,
            headers: all);
    }

    public static Task<HttpResponseMessage> GetAsync(ApiClient client, Guid? company, Guid id)
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendAsync(HttpMethod.Get, AccountsContract.Account(id), company: company);
    }

    public static Task<HttpResponseMessage> ListAsync(ApiClient client, Guid? company, string query = "")
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendAsync(HttpMethod.Get, AccountsContract.Accounts + query, company: company);
    }

    public static string NewKey() => "t05-" + Guid.NewGuid().ToString("N");

    public static KeyValuePair<string, string> Header(string name, string value) => new(name, value);

    /// <summary>Asserts 201 + a body; returns the parsed body and its id.</summary>
    public static async Task<(JsonDocument Body, Guid Id, string Text)> AssertCreatedAsync(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"expected 201, got {(int)response.StatusCode}: {text}");
        var json = JsonDocument.Parse(text);
        var id = json.RootElement.GetProperty("id").GetGuid();
        return (json, id, text);
    }

    /// <summary>
    /// Asserts 400 <c>validation-failed</c> / <c>validation.failed</c> with <c>errors</c> in the list form holding exactly the
    /// expected (field, messageKey) pairs, and the expected <c>params</c> numbers.
    /// </summary>
    public static async Task<JsonDocument> AssertValidationAsync(HttpResponseMessage response, params FieldError[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var json = await Api.AssertProblemAsync(response, AccountsContract.Problems.ValidationFailed);
        AssertErrorList(json.RootElement, expected);
        return json;
    }

    /// <summary>Asserts that <c>errors</c> is the list form with exactly the expected entries (and their params).</summary>
    public static void AssertErrorList(JsonElement problem, params FieldError[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Assert.True(problem.TryGetProperty("errors", out var errors), "problem without errors: " + problem.GetRawText());
        Assert.True(errors.ValueKind == JsonValueKind.Array, "errors is not the list form: " + errors.GetRawText());
        var actual = errors.EnumerateArray()
            .Select(e => (Field: e.GetProperty("field").GetString() ?? string.Empty, Key: e.GetProperty("messageKey").GetString() ?? string.Empty))
            .OrderBy(e => e.Field, StringComparer.Ordinal)
            .ThenBy(e => e.Key, StringComparer.Ordinal)
            .ToList();
        var wanted = expected
            .Select(e => (e.Field, Key: e.MessageKey))
            .OrderBy(e => e.Field, StringComparer.Ordinal)
            .ThenBy(e => e.Key, StringComparer.Ordinal)
            .ToList();
        Assert.True(wanted.SequenceEqual(actual), $"errors: expected [{Describe(wanted)}], got {errors.GetRawText()}");
        foreach (var error in expected.Where(e => e.Param is not null))
        {
            var entry = errors.EnumerateArray().Single(e => e.GetProperty("field").GetString() == error.Field);
            Assert.True(entry.TryGetProperty("params", out var parameters), $"no params on {error.Field}: {entry.GetRawText()}");
            Assert.True(
                parameters.TryGetProperty(error.Param!, out var value) && value.ValueKind == JsonValueKind.Number,
                $"params of {error.Field} lack the number '{error.Param}': {entry.GetRawText()}");
            Assert.Equal(error.Value, value.GetInt32());
        }
    }

    /// <summary>Asserts the exact property set of a JSON object.</summary>
    public static void AssertExactProperties(JsonElement element, IReadOnlyList<string> expected)
    {
        Assert.Equal(JsonValueKind.Object, element.ValueKind);
        var actual = element.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        Assert.Equal(expected.OrderBy(n => n, StringComparer.Ordinal).ToList(), actual);
    }

    /// <summary>Asserts a JSON value is an ISO-8601 time with a zero offset; returns it.</summary>
    public static DateTimeOffset AssertUtcTime(JsonElement value)
    {
        Assert.Equal(JsonValueKind.String, value.ValueKind);
        var text = value.GetString()!;
        Assert.True(
            DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var time),
            "not an ISO-8601 time: " + text);
        Assert.True(text.EndsWith('Z') || text.EndsWith("+00:00", StringComparison.Ordinal), "not UTC: " + text);
        Assert.Equal(TimeSpan.Zero, time.Offset);
        return time;
    }

    public static async Task<long> AccountCountAsync(string app, Guid company) =>
        await Sql.ScalarAsync<long>(app, "SELECT count(*) FROM crm.accounts WHERE company_id = @c", ("c", company));

    public static async Task<AccountRow?> AccountAsync(string app, Guid id)
    {
        var rows = await AccountRowsAsync(app, id, null);
        return rows.SingleOrDefault();
    }

    public static Task<List<AccountRow>> AccountsInAsync(string app, Guid company) => AccountRowsAsync(app, null, company);

    /// <summary>Inserts an account directly (runtime role) with chosen values; returns its id.</summary>
    public static async Task<Guid> SeedAccountAsync(string app, Guid company, string name, string? code = null, Guid? id = null)
    {
        var accountId = id ?? Guid.CreateVersion7();
        await Sql.ExecAsync(
            app,
            """
            INSERT INTO crm.accounts (id, company_id, name, code, country_code, source, created_at, updated_at)
            VALUES (@id, @company, @name, @code, 'MA', 'manual', @at, @at)
            """,
            ("id", accountId),
            ("company", company),
            ("name", name),
            ("code", code),
            ("at", AuditData.SyntheticNow));
        return accountId;
    }

    /// <summary>Idempotency records with this key (any scope), on the administrator connection.</summary>
    public static async Task<List<IdempotencyRow>> IdempotencyRowsAsync(string admin, string key)
    {
        await using var connection = new Npgsql.NpgsqlConnection(admin);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new Npgsql.NpgsqlCommand(
            """
            SELECT company_id, principal_id, operation, key, octet_length(request_fingerprint), response_status_code,
                   response_headers::text, response_body, created_at, expires_at
            FROM core.idempotency_records WHERE key = @key ORDER BY created_at, id
            """,
            connection);
        command.Parameters.AddWithValue("key", key);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<IdempotencyRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(new IdempotencyRow(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetInt32(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetFieldValue<DateTimeOffset>(8),
                reader.GetFieldValue<DateTimeOffset>(9)));
        }

        return rows;
    }

    /// <summary>Success rows of <see cref="AccountsContract.CreatedAction"/> in a company.</summary>
    public static Task<List<AuditRow>> CreatedRowsAsync(string admin, Guid company, string? objectId = null) =>
        AuditData.RowsAsync(admin, AccountsContract.CreatedAction, companyId: company, objectId: objectId, outcome: "success");

    /// <summary>A manual clock at the current second (whole seconds, so PostgreSQL's microseconds compare exactly).</summary>
    public static ManualTimeProvider ClockAtNow()
    {
        var now = DateTimeOffset.UtcNow;
        return new ManualTimeProvider(new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, TimeSpan.Zero));
    }

    public static Action<IServiceCollection> UseClock(TimeProvider clock) =>
        services => services.AddSingleton(clock);

    private static async Task<List<AccountRow>> AccountRowsAsync(string app, Guid? id, Guid? company)
    {
        await using var connection = new Npgsql.NpgsqlConnection(app);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new Npgsql.NpgsqlCommand(
            """
            SELECT id, company_id, name, code, ice, email, phone, city, country_code, source, created_at, created_by, updated_at,
                   updated_by, char_length(name)
            FROM crm.accounts
            WHERE (@id::uuid IS NULL OR id = @id::uuid) AND (@company::uuid IS NULL OR company_id = @company::uuid)
            ORDER BY created_at, id
            """,
            connection);
        command.Parameters.AddWithValue("id", (object?)id ?? DBNull.Value);
        command.Parameters.AddWithValue("company", (object?)company ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<AccountRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(new AccountRow(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetString(8),
                reader.GetString(9),
                reader.GetFieldValue<DateTimeOffset>(10),
                reader.IsDBNull(11) ? null : reader.GetGuid(11),
                reader.GetFieldValue<DateTimeOffset>(12),
                reader.IsDBNull(13) ? null : reader.GetGuid(13),
                reader.GetInt32(14)));
        }

        return rows;
    }

    private static string Describe(IEnumerable<(string Field, string Key)> entries) =>
        string.Join(", ", entries.Select(e => e.Field + ":" + e.Key));
}
