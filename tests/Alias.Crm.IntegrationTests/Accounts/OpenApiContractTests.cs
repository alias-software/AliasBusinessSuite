using System.Text.Json;
using System.Text.RegularExpressions;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// T05 brief item 6 and T08 F3: the committed <c>openapi/crm.v1.json</c> equals the document the host generates in process
/// (drift check, in the <c>dotnet test -c Release</c> gate), pins every problem slug and message key in its enums, covers
/// every <c>/api/v1</c> operation of the host, and the AT-M1-03 create response validates against its schema.
/// </summary>
public sealed partial class OpenApiContractTests
{
    private readonly PostgresFixture _db;

    public OpenApiContractTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-03 T05 drift check: the committed OpenAPI document equals the document generated in process")]
    public async Task OpenApiDocumentHasNoDrift()
    {
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient(); // starts the host
        var generated = OpenApiSupport.Normalise(await OpenApiSupport.GenerateAsync(host.Services));
        var path = OpenApiSupport.CommittedPath();

        if (Environment.GetEnvironmentVariable(AccountsContract.OpenApi.UpdateVariable) == "1")
        {
            Assert.True(
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI")),
                $"{AccountsContract.OpenApi.UpdateVariable} is refused in CI: the committed document is updated locally only");
            OpenApiSupport.Write(path, generated);
        }

        Assert.True(File.Exists(path), $"{AccountsContract.OpenApi.DocumentPath} is missing. Regenerate it with: {AccountsContract.OpenApi.UpdateCommand}");
        var committed = OpenApiSupport.Normalise(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        var difference = OpenApiSupport.FirstDifference(committed, generated);
        Assert.True(
            difference is null,
            $"OpenAPI drift in {AccountsContract.OpenApi.DocumentPath} ({difference}). Review the API change, then regenerate with: {AccountsContract.OpenApi.UpdateCommand}");
    }

    [Fact(DisplayName = "AT-M1-03 T05 drift check self-test: member order and line endings are ignored, any content change is reported")]
    public void DriftCheckDetectsChanges()
    {
        const string Document = "{\"openapi\":\"3.1.1\",\"paths\":{\"/b\":{},\"/a\":{\"get\":{\"responses\":{\"200\":{}}}}},\"info\":{\"title\":\"t\"}}";
        const string Reordered = "{\r\n\"info\":{\"title\":\"t\"},\r\n\"paths\":{\"/a\":{\"get\":{\"responses\":{\"200\":{}}}},\"/b\":{}},\"openapi\":\"3.1.1\"}";
        const string Changed = "{\"openapi\":\"3.1.1\",\"paths\":{\"/b\":{},\"/a\":{\"get\":{\"responses\":{\"201\":{}}}}},\"info\":{\"title\":\"t\"}}";
        const string ArrayOrder = "{\"openapi\":\"3.1.1\",\"tags\":[\"x\",\"y\"]}";
        const string ArraySwapped = "{\"openapi\":\"3.1.1\",\"tags\":[\"y\",\"x\"]}";

        var normal = OpenApiSupport.Normalise(Document);

        Assert.Null(OpenApiSupport.FirstDifference(normal, OpenApiSupport.Normalise(Reordered)));
        Assert.NotNull(OpenApiSupport.FirstDifference(normal, OpenApiSupport.Normalise(Changed)));
        Assert.NotNull(OpenApiSupport.FirstDifference(OpenApiSupport.Normalise(ArrayOrder), OpenApiSupport.Normalise(ArraySwapped)));
        Assert.DoesNotContain("\r", normal, StringComparison.Ordinal);
        Assert.EndsWith("\n", normal, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "T05 F3 the OpenAPI AliasProblemType enum contains every problem slug the host sends")]
    public void ProblemTypeEnumPinsEverySlug()
    {
        using var document = OpenApiSupport.Committed();
        var root = document.RootElement;
        var schema = OpenApiSupport.At(root, "components", "schemas", AccountsContract.OpenApi.ProblemTypeSchema);
        Assert.True(schema is not null, "no schema " + AccountsContract.OpenApi.ProblemTypeSchema);

        var values = OpenApiSupport.EnumValues(root, schema!.Value);

        Assert.Empty(AccountsContract.AllProblemSlugs().Except(values, StringComparer.Ordinal));
        Assert.Equal(values.Count, values.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact(DisplayName = "T05 F3 the OpenAPI AliasMessageKey enum contains every message key the host sends, all dotted snake_case (D-34)")]
    public void MessageKeyEnumPinsEveryKey()
    {
        using var document = OpenApiSupport.Committed();
        var root = document.RootElement;
        var schema = OpenApiSupport.At(root, "components", "schemas", AccountsContract.OpenApi.MessageKeySchema);
        Assert.True(schema is not null, "no schema " + AccountsContract.OpenApi.MessageKeySchema);

        var values = OpenApiSupport.EnumValues(root, schema!.Value);

        Assert.Empty(AccountsContract.AllMessageKeys().Except(values, StringComparer.Ordinal));
        Assert.All(values, key => Assert.Matches(SnakeCaseKey(), key));
    }

    [Fact(DisplayName = "T05 F3 every message key pinned by the .NET contracts is dotted snake_case (D-34)")]
    public void ContractKeysAreSnakeCase()
    {
        Assert.All(AccountsContract.AllMessageKeys(), key => Assert.Matches(SnakeCaseKey(), key));
    }

    [Fact(DisplayName = "T05 F3 the OpenAPI document describes every api v1 operation of the host")]
    public async Task DocumentCoversEveryApiOperation()
    {
        using var document = OpenApiSupport.Committed();
        await using var host = new CrmHost(_db.App());
        var endpoints = EndpointAuthorizationTests.ApiEndpoints(host.Services);
        Assert.NotEmpty(endpoints);

        var missing = endpoints
            .Where(e => OpenApiSupport.At(document.RootElement, "paths", e.Template, e.Method.ToLowerInvariant()) is null)
            .Select(e => e.Key)
            .ToList();

        Assert.Empty(missing);
    }

    [Fact(DisplayName = "T05 F3 every operation except login requires the session security scheme; login declares none")]
    public void OperationsDeclareSecurity()
    {
        using var document = OpenApiSupport.Committed();
        var root = document.RootElement;
        var schemes = OpenApiSupport.At(root, "components", "securitySchemes");
        Assert.True(schemes is not null && schemes.Value.EnumerateObject().Any(), "no security scheme in components");
        var global = OpenApiSupport.At(root, "security");

        var violations = new List<string>();
        foreach (var path in root.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject().Where(o => o.Value.ValueKind == JsonValueKind.Object && o.Value.TryGetProperty("responses", out _)))
            {
                var security = operation.Value.TryGetProperty("security", out var own) ? own : global;
                var secured = security is { ValueKind: JsonValueKind.Array } s && s.GetArrayLength() > 0;
                var isLogin = path.Name == AuthContract.Login && operation.Name == "post";
                if (secured == isLogin)
                {
                    violations.Add(operation.Name.ToUpperInvariant() + " " + path.Name + (isLogin ? " must declare security: []" : " has no security requirement"));
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact(DisplayName = "T05 F3 the Account schema has exactly the contract fields and source is the manual/erp enum")]
    public void AccountSchemaMatchesContract()
    {
        using var document = OpenApiSupport.Committed();
        var root = document.RootElement;
        var account = OpenApiSupport.At(root, "components", "schemas", AccountsContract.OpenApi.AccountSchema);
        Assert.True(account is not null, "no schema " + AccountsContract.OpenApi.AccountSchema);

        Assert.Equal(
            AccountsContract.AccountFields.OrderBy(f => f, StringComparer.Ordinal).ToList(),
            OpenApiSupport.PropertyNames(root, account!.Value));
        var source = OpenApiSupport.At(OpenApiSupport.Resolve(root, account.Value), "properties", "source");
        Assert.True(source is not null);
        Assert.Equal("erp|manual", string.Join("|", CollectEnum(root, source!.Value).OrderBy(v => v, StringComparer.Ordinal)));
    }

    [Fact(DisplayName = "T05 F3 the accounts operations document their problem responses and the Idempotency-Key header")]
    public void AccountsOperationsDocumentProblems()
    {
        using var document = OpenApiSupport.Committed();
        var root = document.RootElement;

        AssertResponses(root, AccountsContract.Accounts, "post", "201", "400", "401", "403", "409", "422");
        AssertResponses(root, AccountsContract.Accounts, "get", "200", "400", "401", "403");
        AssertResponses(root, AccountsContract.AccountTemplate, "get", "200", "401", "403", "404");
        Assert.NotNull(OpenApiSupport.At(root, "paths", AccountsContract.Accounts, "post", "responses", "201", "content", "application/json"));

        var parameters = OpenApiSupport.At(root, "paths", AccountsContract.Accounts, "post", "parameters");
        Assert.True(parameters is not null, "POST accounts declares no parameters");
        Assert.Contains(
            parameters!.Value.EnumerateArray().Select(p => OpenApiSupport.Resolve(root, p)),
            p => p.GetProperty("in").GetString() == "header"
                && string.Equals(p.GetProperty("name").GetString(), AccountsContract.IdempotencyHeader, StringComparison.OrdinalIgnoreCase));
    }

    [Fact(DisplayName = "AT-M1-03 the create response validates against the committed OpenAPI schema")]
    public async Task CreateResponseMatchesCommittedSchema()
    {
        using var document = OpenApiSupport.Committed();
        var root = document.RootElement;
        var schema = OpenApiSupport.At(root, "paths", AccountsContract.Accounts, "post", "responses", "201", "content", "application/json", "schema");
        Assert.True(schema is not null, "no 201 application/json schema on POST " + AccountsContract.Accounts);
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var full = await AccountsApi.CreateAsync(
            s.Client,
            s.Company,
            AccountsApi.Body("Atlas Schéma").With("code", "SCH-1").With("ice", "001234567000089").With("email", "schema@atlas.example")
                .With("phone", "0522000000").With("city", "Rabat").With("countryCode", "MA"));
        using var minimal = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body("Atlas Minimal"));

        foreach (var response in new[] { full, minimal })
        {
            var (json, _, text) = await AccountsApi.AssertCreatedAsync(response);
            using (json)
            {
                var errors = OpenApiSupport.Validate(root, schema!.Value, json.RootElement);
                Assert.True(errors.Count == 0, "response does not match the committed schema: " + string.Join("; ", errors) + " — " + text);
                Assert.Equal(
                    OpenApiSupport.PropertyNames(root, schema.Value),
                    json.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList());
            }
        }
    }

    [Fact(DisplayName = "AT-M1-05 the list and get responses validate against the committed OpenAPI schema")]
    public async Task ReadResponsesMatchCommittedSchema()
    {
        using var document = OpenApiSupport.Committed();
        var root = document.RootElement;
        var listSchema = OpenApiSupport.At(root, "paths", AccountsContract.Accounts, "get", "responses", "200", "content", "application/json", "schema");
        var getSchema = OpenApiSupport.At(root, "paths", AccountsContract.AccountTemplate, "get", "responses", "200", "content", "application/json", "schema");
        Assert.True(listSchema is not null && getSchema is not null, "no 200 application/json schema on the accounts GET operations");
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var id = await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Atlas Lecture", "LEC-1");

        using var list = await AccountsApi.ListAsync(s.Client, s.Company);
        using var get = await AccountsApi.GetAsync(s.Client, s.Company, id);

        using var listJson = await Api.AssertOkJsonAsync(list);
        using var getJson = await Api.AssertOkJsonAsync(get);
        Assert.Empty(OpenApiSupport.Validate(root, listSchema!.Value, listJson.RootElement));
        Assert.Empty(OpenApiSupport.Validate(root, getSchema!.Value, getJson.RootElement));
    }

    [Fact(DisplayName = "T05 F3 the schema checker self-test rejects a wrong type, a missing required member and an extra member")]
    public void SchemaCheckerSelfTest()
    {
        using var document = JsonDocument.Parse(
            """
            {"components":{"schemas":{"A":{"type":"object","additionalProperties":false,"required":["id","code"],
              "properties":{"id":{"type":"string","format":"uuid"},"code":{"type":["string","null"]},
              "source":{"enum":["manual","erp"]}}}}}}
            """);
        var root = document.RootElement;
        using var refSchema = JsonDocument.Parse("{\"$ref\":\"#/components/schemas/A\"}");
        var schema = refSchema.RootElement;

        using var valid = JsonDocument.Parse("{\"id\":\"019b0000-0000-7000-8000-000000000001\",\"code\":null,\"source\":\"erp\"}");
        using var wrongType = JsonDocument.Parse("{\"id\":\"019b0000-0000-7000-8000-000000000001\",\"code\":5}");
        using var missing = JsonDocument.Parse("{\"id\":\"019b0000-0000-7000-8000-000000000001\"}");
        using var extra = JsonDocument.Parse("{\"id\":\"019b0000-0000-7000-8000-000000000001\",\"code\":\"c\",\"companyId\":\"x\"}");
        using var badEnum = JsonDocument.Parse("{\"id\":\"019b0000-0000-7000-8000-000000000001\",\"code\":\"c\",\"source\":\"other\"}");
        using var badUuid = JsonDocument.Parse("{\"id\":\"not-a-uuid\",\"code\":\"c\"}");

        Assert.Empty(OpenApiSupport.Validate(root, schema, valid.RootElement));
        Assert.NotEmpty(OpenApiSupport.Validate(root, schema, wrongType.RootElement));
        Assert.NotEmpty(OpenApiSupport.Validate(root, schema, missing.RootElement));
        Assert.NotEmpty(OpenApiSupport.Validate(root, schema, extra.RootElement));
        Assert.NotEmpty(OpenApiSupport.Validate(root, schema, badEnum.RootElement));
        Assert.NotEmpty(OpenApiSupport.Validate(root, schema, badUuid.RootElement));
    }

    private static void AssertResponses(JsonElement root, string path, string method, params string[] statuses)
    {
        var responses = OpenApiSupport.At(root, "paths", path, method, "responses");
        Assert.True(responses is not null, $"no {method.ToUpperInvariant()} {path} in the document");
        foreach (var status in statuses)
        {
            var response = OpenApiSupport.At(responses!.Value, status);
            Assert.True(response is not null, $"{method.ToUpperInvariant()} {path} does not document {status}");
            if (status[0] is '4' or '5')
            {
                var resolved = OpenApiSupport.Resolve(root, response!.Value);
                Assert.True(
                    OpenApiSupport.At(resolved, "content", AuthContract.ProblemJson) is not null,
                    $"{method.ToUpperInvariant()} {path} {status} is not documented as {AuthContract.ProblemJson}");
            }
        }
    }

    /// <summary>Enum values of a property schema, through <c>$ref</c>, <c>oneOf</c>/<c>anyOf</c> (a nullable enum).</summary>
    private static IEnumerable<string> CollectEnum(JsonElement root, JsonElement schema)
    {
        var resolved = OpenApiSupport.Resolve(root, schema);
        if (resolved.TryGetProperty("enum", out var values))
        {
            return values.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!);
        }

        foreach (var keyword in new[] { "oneOf", "anyOf", "allOf" })
        {
            if (resolved.TryGetProperty(keyword, out var options))
            {
                return options.EnumerateArray().SelectMany(o => CollectEnum(root, o)).ToList();
            }
        }

        return Array.Empty<string>();
    }

    [GeneratedRegex("^[a-z0-9_]+(\\.[a-z0-9_]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex SnakeCaseKey();
}
