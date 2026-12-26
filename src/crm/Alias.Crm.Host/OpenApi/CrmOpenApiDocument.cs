using System.Globalization;
using System.Text.Json.Nodes;
using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Idempotency;
using Alias.Core.AspNetCore.Security;
using Alias.Crm.Accounts;
using Alias.Crm.Host.Connect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.OpenApi;

namespace Alias.Crm.Host.OpenApi;

/// <summary>
/// The OpenAPI document of the CRM API v1 (ADR-0008, T05 brief item 6). It is generated in process and committed as
/// <c>openapi/crm.v1.json</c>; a test fails on any difference. The host maps no <c>/openapi</c> endpoint, so the document is
/// never served.
/// <para>
/// What every endpoint of a kind has in common (session, company header, antiforgery header, idempotency, problem
/// responses) is derived from the endpoint metadata that enforces it, so an endpoint cannot forget to document it.
/// </para>
/// </summary>
public static class CrmOpenApiDocument
{
    private const string DocumentName = "crm.v1";

    private const string ApiPrefix = "api/v1/";

    private const string ProblemJson = "application/problem+json";

    private const string SessionScheme = "aliasSession";

    private const string ProblemSchema = "AliasProblem";

    private const string FieldErrorSchema = "AliasFieldError";

    private const string ProblemTypeSchema = "AliasProblemType";

    private const string MessageKeySchema = "AliasMessageKey";

    /// <summary>Registers the document generator (no endpoint).</summary>
    public static IServiceCollection AddCrmOpenApiDocument(this IServiceCollection services) =>
        services.AddOpenApi(DocumentName, static options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.ShouldInclude = static api => api.RelativePath?.StartsWith(ApiPrefix, StringComparison.Ordinal) == true;
            options.CreateSchemaReferenceId = static type =>
                type.Type == typeof(AccountResponse) ? "Account" : OpenApiOptions.CreateDefaultSchemaReferenceId(type);
            options.AddSchemaTransformer(static (schema, _, _) =>
            {
                DescribeNumber(schema);
                return Task.CompletedTask;
            });
            options.AddOperationTransformer(DescribeOperationAsync);
            options.AddDocumentTransformer(static (document, _, _) =>
            {
                DescribeDocument(document);
                return Task.CompletedTask;
            });
        });

    /// <summary>The document of a started host, as OpenAPI 3.1 JSON.</summary>
    public static async Task<string> GenerateJsonAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var document = await scope.ServiceProvider
            .GetRequiredKeyedService<IOpenApiDocumentProvider>(DocumentName)
            .GetOpenApiDocumentAsync(cancellationToken)
            .ConfigureAwait(false);
        return await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The web JSON defaults also read numbers from strings, so the generator documents "integer or string". The API sends
    /// numbers only, and the contract says so.
    /// </summary>
    private static void DescribeNumber(OpenApiSchema schema)
    {
        if (schema.Type is { } type
            && type.HasFlag(JsonSchemaType.String)
            && (type & (JsonSchemaType.Integer | JsonSchemaType.Number)) != 0)
        {
            schema.Type = type & ~JsonSchemaType.String;
            schema.Pattern = null;
        }
    }

    private static async Task DescribeOperationAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        var document = context.Document ?? throw new InvalidOperationException("No OpenAPI document in the transformer context.");
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var problems = new SortedSet<int>();
        operation.Parameters ??= new List<IOpenApiParameter>();
        operation.Responses ??= new OpenApiResponses();

        var anonymous = metadata.OfType<IAllowAnonymous>().Any();
        if (anonymous)
        {
            operation.Security = new List<OpenApiSecurityRequirement>();
        }
        else
        {
            var requirement = new OpenApiSecurityRequirement();
            requirement[new OpenApiSecuritySchemeReference(SessionScheme, document)] = new List<string>();
            operation.Security = new List<OpenApiSecurityRequirement> { requirement };
            problems.Add(StatusCodes.Status401Unauthorized);
            if (metadata.OfType<IAuthorizeData>().Any(static a => a.Policy is not null and not AliasSession.AuthenticatedPolicy))
            {
                operation.Parameters.Add(Header(
                    AliasSession.CompanyHeaderName,
                    "Active company; the user must be a member of it.",
                    required: true,
                    new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" }));
                problems.Add(StatusCodes.Status400BadRequest);
                problems.Add(StatusCodes.Status403Forbidden);
            }

            if (context.Description.HttpMethod is { } method && !HttpMethods.IsGet(method))
            {
                operation.Parameters.Add(Header(
                    AliasSession.AntiforgeryHeaderName,
                    "Antiforgery request token from GET /api/v1/auth/antiforgery.",
                    required: true,
                    new OpenApiSchema { Type = JsonSchemaType.String }));
                problems.Add(StatusCodes.Status400BadRequest);
            }
        }

        foreach (var parameter in metadata.OfType<QueryParameterMetadata>())
        {
            operation.Parameters.Add(Query(parameter));
            problems.Add(StatusCodes.Status400BadRequest);
        }

        if (metadata.OfType<JsonBodyMetadata>().FirstOrDefault() is { } body)
        {
            var schema = await context.GetOrCreateSchemaAsync(body.BodyType, null, cancellationToken).ConfigureAwait(false);
            document.AddComponent(body.BodyType.Name, schema);
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = Content("application/json", new OpenApiSchemaReference(body.BodyType.Name, document))
            };
            problems.Add(StatusCodes.Status400BadRequest);
            problems.Add(StatusCodes.Status415UnsupportedMediaType);
        }

        if (metadata.OfType<IdempotentOperationMetadata>().Any())
        {
            operation.Parameters.Add(Header(
                IdempotencyEndpointExtensions.HeaderName,
                "Optional. The same key with the same request returns the first response again for 24 hours; with a different request it is refused (422).",
                required: false,
                new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    MinLength = 1,
                    MaxLength = IdempotencyEndpointExtensions.MaxKeyLength,
                    Pattern = "^[!-~]+$"
                }));
            problems.Add(StatusCodes.Status400BadRequest);
            problems.Add(StatusCodes.Status409Conflict);
            problems.Add(StatusCodes.Status422UnprocessableEntity);
        }

        if (metadata.OfType<EnableRateLimitingAttribute>().Any())
        {
            problems.Add(StatusCodes.Status429TooManyRequests);
        }

        // Problems declared by an endpoint (ProducesProblem) are documented with the same schema.
        problems.UnionWith(operation.Responses
            .Where(static r => r.Value.Content?.ContainsKey(ProblemJson) == true)
            .Select(static r => int.Parse(r.Key, CultureInfo.InvariantCulture)));
        foreach (var status in problems)
        {
            operation.Responses[status.ToString(CultureInfo.InvariantCulture)] = new OpenApiResponse
            {
                Description = ReasonPhrases.GetReasonPhrase(status),
                Content = Content(ProblemJson, new OpenApiSchemaReference(ProblemSchema, document))
            };
        }
    }

    private static void DescribeDocument(OpenApiDocument document)
    {
        document.Info = new OpenApiInfo { Title = "ALIAS CRM API", Version = "v1" };

        // Set by the generator from the running server's address: not part of the contract.
        document.Servers = null;
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);

        // The framework's problem schema is replaced by the ALIAS one, which has the message key and the field errors.
        document.Components.Schemas.Remove("ProblemDetails");
        document.AddComponent(SessionScheme, new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Cookie,
            Name = AliasSession.CookieName,
            Description = "Session cookie set by POST /api/v1/auth/login."
        });
        document.AddComponent(ProblemTypeSchema, Enumeration(
            "Every problem slug: the last segment of a problem's type.",
            ProblemCatalogue.Slugs(typeof(CrmProblemSlugs), typeof(ConnectProblemSlugs))));
        document.AddComponent(MessageKeySchema, Enumeration(
            "Every message key of a problem or a field error; the client translates it.",
            ProblemCatalogue.Keys(typeof(CrmMessageKeys), typeof(ConnectMessageKeys))));
        document.AddComponent(FieldErrorSchema, FieldError(document));
        document.AddComponent(ProblemSchema, Problem(document));
    }

    private static OpenApiSchema Problem(OpenApiDocument document)
    {
        var properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        properties["type"] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = Problems.TypePrefix + "<slug>, with a slug of " + ProblemTypeSchema + "."
        };
        properties["title"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Fixed English text for developers; never shown to users." };
        properties["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };
        properties["messageKey"] = new OpenApiSchemaReference(MessageKeySchema, document);
        properties["traceId"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Correlation id for support." };
        properties["errors"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Array,
            Items = new OpenApiSchemaReference(FieldErrorSchema, document),
            Description = "Field errors of a validation problem."
        };
        properties[ConnectProblems.ActiveRunIdMember] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Format = "uuid",
            Description = "Only with " + ConnectProblemSlugs.SyncAlreadyRunning + ": the run in progress."
        };
        return new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = "RFC 9457 problem details.",
            Properties = properties,
            Required = new HashSet<string>(StringComparer.Ordinal) { "type", "title", "status", "messageKey", "traceId" }
        };
    }

    private static OpenApiSchema FieldError(OpenApiDocument document)
    {
        var properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        properties["field"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Name of the body member, query parameter or header." };
        properties["messageKey"] = new OpenApiSchemaReference(MessageKeySchema, document);
        properties["params"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = "Values for the message, e.g. min or max.",
            AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" }
        };
        return new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Properties = properties,
            Required = new HashSet<string>(StringComparer.Ordinal) { "field", "messageKey" }
        };
    }

    private static OpenApiSchema Enumeration(string description, IReadOnlyList<string> values) =>
        new()
        {
            Type = JsonSchemaType.String,
            Description = description,
            Enum = values.Select(static value => (JsonNode)JsonValue.Create(value)).ToList()
        };

    private static OpenApiParameter Header(string name, string description, bool required, OpenApiSchema schema) =>
        new()
        {
            Name = name,
            In = ParameterLocation.Header,
            Description = description,
            Required = required,
            Schema = schema
        };

    private static OpenApiParameter Query(QueryParameterMetadata parameter)
    {
        var schema = parameter.IsInteger
            ? new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Format = "int32",
                Minimum = parameter.Minimum?.ToString(CultureInfo.InvariantCulture),
                Maximum = parameter.Maximum?.ToString(CultureInfo.InvariantCulture)
            }
            : new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                MinLength = parameter.Minimum,
                MaxLength = parameter.Maximum
            };
        if (parameter.Default is { } value)
        {
            schema.Default = JsonValue.Create(value);
        }

        return new OpenApiParameter
        {
            Name = parameter.Name,
            In = ParameterLocation.Query,
            Description = parameter.Description,
            Schema = schema
        };
    }

    private static Dictionary<string, OpenApiMediaType> Content(string mediaType, IOpenApiSchema schema)
    {
        var content = new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal);
        content[mediaType] = new OpenApiMediaType { Schema = schema };
        return content;
    }
}
