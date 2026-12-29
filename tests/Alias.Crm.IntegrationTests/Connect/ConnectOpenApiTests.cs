using System.Text.Json;
using Alias.Crm.IntegrationTests.Auth;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// The Connect part of the committed OpenAPI document (T06b brief item 1; the document and its drift test are T05): the three
/// operations with their statuses, the new slugs and message keys, no secret reference.
/// </summary>
public sealed class ConnectOpenApiTests
{
    [Theory(DisplayName = "AT-M1-02 the committed OpenAPI document describes the T06b operation and its statuses")]
    [InlineData(ConnectContract.SyncRuns, "post", "201 400 401 403 404 409 422 503")]
    [InlineData(ConnectContract.RunTemplate, "get", "200 401 403 404")]
    [InlineData(ConnectContract.Connections, "get", "200 400 401 403")]
    public void DocumentDescribesTheOperation(string path, string method, string statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);
        using var document = Committed();
        Assert.True(
            document.RootElement.GetProperty("paths").TryGetProperty(path, out var item) && item.TryGetProperty(method, out _),
            $"{ConnectContract.OpenApiDocument} has no {method} {path}");
        var operation = item.GetProperty(method);

        Assert.Empty(statuses.Split(' ').Except(operation.GetProperty("responses").EnumerateObject().Select(r => r.Name)));
        if (method == "post")
        {
            Assert.Contains(ConnectContract.IdempotencyHeader, operation.GetProperty("parameters").GetRawText(), StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "AT-M1-02 the committed OpenAPI enums contain the T06b slugs and message keys, and no secret reference is described")]
    public void EnumsContainTheNewValues()
    {
        using var document = Committed();
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var slugs = Values(schemas.GetProperty("AliasProblemType"));
        var keys = Values(schemas.GetProperty("AliasMessageKey"));

        Assert.All(ConnectContract.Problems.Added, p => Assert.Contains(p.Slug, slugs));
        Assert.All(ConnectContract.Problems.Added, p => Assert.Contains(p.MessageKey, keys));
        Assert.Contains(ConnectContract.Keys.ObjectUnsupported, keys);
        Assert.DoesNotContain("secretReference", document.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    private static List<string> Values(JsonElement schema) =>
        schema.GetProperty("enum").EnumerateArray().Select(v => v.GetString()!).ToList();

    private static JsonDocument Committed()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AliasBusinessSuite.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var path = Path.Combine(directory.FullName, "openapi", "crm.v1.json");
        Assert.True(File.Exists(path), $"the committed OpenAPI document {ConnectContract.OpenApiDocument} is missing (T05 creates it)");
        return JsonDocument.Parse(File.ReadAllText(path));
    }
}
