using System.Net;
using System.Text;
using System.Text.Json;
using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.OpenApi;
using Alias.Core.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alias.Core.Tests;

/// <summary>JSON bodies and OpenAPI conventions, on a small host without database (loopback, port chosen by the system).</summary>
public sealed class ApiConventionTests
{
    private const string Full = """{"name":"Atlas","city":null,"version":3}""";

    [Theory(DisplayName = "M2 F1 a full body needs every member, null included, and a version")]
    [InlineData(Full, "")]
    [InlineData("""{"NAME":"Atlas","City":null,"Version":3,"companyId":"x"}""", "")]
    [InlineData("""{"version":3}""", "name:validation.missing_member,city:validation.missing_member")]
    [InlineData("""{"name":"Atlas"}""", "city:validation.missing_member,version:validation.required")]
    [InlineData("""{"name":"Atlas","city":null,"version":null}""", "version:validation.required")]
    public async Task FullBody(string json, string expected)
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, "/api/v1/rows/1", json);

        Assert.Equal(expected.Length == 0 ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
        if (expected.Length > 0)
        {
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.Equal(
                expected,
                string.Join(',', problem.RootElement.GetProperty("errors").EnumerateArray()
                    .Select(e => e.GetProperty("field").GetString() + ":" + e.GetProperty("messageKey").GetString())));
        }
    }

    [Theory(DisplayName = "M2 F1 the largest body is set per endpoint")]
    [InlineData("/api/v1/rows/1", 0, HttpStatusCode.OK)]
    [InlineData("/api/v1/rows/1", 1000, HttpStatusCode.BadRequest)]
    [InlineData("/api/v1/large/1", 1000, HttpStatusCode.OK)]
    public async Task BodySize(string path, int padding, HttpStatusCode expected)
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, path, Full + new string(' ', padding));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact(DisplayName = "M2 F1 OpenAPI names a page after its items and describes money as text")]
    public async Task Document()
    {
        await using var app = await StartAsync();

        using var document = JsonDocument.Parse(
            await ApiDocument.GenerateJsonAsync(app.Services, "test", TestContext.Current.CancellationToken));

        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.Equal("#/components/schemas/RowResponse", schemas.GetProperty("RowPage").GetProperty("properties").GetProperty("items").GetProperty("items").GetProperty("$ref").GetString());
        Assert.Equal("#/components/schemas/Money", schemas.GetProperty("RowResponse").GetProperty("properties").GetProperty("price").GetProperty("$ref").GetString());
        Assert.Equal("string", schemas.GetProperty("Money").GetProperty("properties").GetProperty("amount").GetProperty("type").GetString());
        Assert.Contains("\"-name\"", document.RootElement.GetProperty("paths").GetProperty("/api/v1/rows").GetRawText(), StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage> SendAsync(WebApplication app, string path, string json)
    {
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        return await client.PutAsync(new Uri(path, UriKind.Relative), content, TestContext.Current.CancellationToken);
    }

    private static async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddProblemDetails();
        builder.Services.AddOpenApi("test", static options => options.UseAliasConventions(new ApiDocumentConventions("Test", [], [])));
        var app = builder.Build();
        app.MapPut("/api/v1/rows/{id}", static (string id) => Results.Ok()).WithFullJsonBody<RowBody>(maxBytes: 200);
        app.MapPut("/api/v1/large/{id}", static (string id) => Results.Ok()).WithFullJsonBody<RowBody>(maxBytes: 5000);
        app.MapGet("/api/v1/rows", static () => Results.Ok())
            .WithMetadata(new QueryParameterMetadata("sort", false, "Sort.") { Allowed = ["name", "-name"] })
            .Produces<PageResponse<RowResponse>>();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private sealed record RowBody(string? Name, string? City, int? Version) : IVersionedBody;

    private sealed record RowResponse(Guid Id, Money Price);
}
