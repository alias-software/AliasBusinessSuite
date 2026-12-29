using Alias.Core.AspNetCore.OpenApi;
using Alias.Crm.Accounts;
using Alias.Crm.Host.Connect;
using Microsoft.OpenApi;

namespace Alias.Crm.Host.OpenApi;

/// <summary>
/// The OpenAPI document of the CRM API v1 (ADR-0008, T05 brief item 6). It is generated in process and committed as
/// <c>openapi/crm.v1.json</c>; a test fails on any difference. The host maps no <c>/openapi</c> endpoint, so the document is
/// never served. The conventions of every ALIAS API are in <see cref="ApiDocument"/>.
/// </summary>
public static class CrmOpenApiDocument
{
    private const string DocumentName = "crm.v1";

    /// <summary>Registers the document generator (no endpoint).</summary>
    public static IServiceCollection AddCrmOpenApiDocument(this IServiceCollection services)
    {
        var names = new Dictionary<Type, string>();
        names[typeof(AccountResponse)] = "Account";
        var conventions = new ApiDocumentConventions(
            "ALIAS CRM API",
            [typeof(CrmProblemSlugs), typeof(ConnectProblemSlugs)],
            [typeof(CrmMessageKeys), typeof(ConnectMessageKeys)])
        {
            SchemaNames = names,
            AddProblemMembers = static members => members[ConnectProblems.ActiveRunIdMember] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "uuid",
                Description = "Only with " + ConnectProblemSlugs.SyncAlreadyRunning + ": the run in progress."
            }
        };
        return services.AddOpenApi(DocumentName, options => options.UseAliasConventions(conventions));
    }

    /// <summary>The document of a started host, as OpenAPI 3.1 JSON.</summary>
    public static Task<string> GenerateJsonAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        ApiDocument.GenerateJsonAsync(services, DocumentName, cancellationToken);
}
