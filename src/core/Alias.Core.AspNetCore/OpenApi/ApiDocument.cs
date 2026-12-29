using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Idempotency;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Alias.Core.AspNetCore.OpenApi;

/// <summary>What one product adds to the OpenAPI conventions of every ALIAS API.</summary>
/// <param name="Title">Title of the document.</param>
/// <param name="ProblemSlugs">The classes with the problem slugs of the product, added to <see cref="Security.ProblemSlugs"/>.</param>
/// <param name="MessageKeys">The classes with the message keys of the product, added to <see cref="Security.MessageKeys"/>.</param>
public sealed record ApiDocumentConventions(string Title, IReadOnlyList<Type> ProblemSlugs, IReadOnlyList<Type> MessageKeys)
{
    /// <summary>Component names that differ from the type name.</summary>
    public IReadOnlyDictionary<Type, string> SchemaNames { get; init; } = new Dictionary<Type, string>();

    /// <summary>Adds the extension members that problems of this product have.</summary>
    public Action<IDictionary<string, IOpenApiSchema>>? AddProblemMembers { get; init; }
}

/// <summary>
/// The OpenAPI conventions of every ALIAS API (ADR-0008). What every endpoint of a kind has in common (session, company header,
/// antiforgery header, idempotency, problem responses) is derived from the endpoint metadata that enforces it, so an endpoint
/// cannot forget to document it.
/// </summary>
public static class ApiDocument
{
    private const string ApiPrefix = "api/v1/";

    private const string ProblemJson = "application/problem+json";

    private const string SessionScheme = "aliasSession";

    private const string ProblemSchema = "AliasProblem";

    private const string FieldErrorSchema = "AliasFieldError";

    private const string ProblemTypeSchema = "AliasProblemType";

    private const string MessageKeySchema = "AliasMessageKey";

    private static readonly string[] ItemSuffixes = ["Response", "Item"];

    /// <summary>Applies the conventions to the options of <c>AddOpenApi</c>.</summary>
    public static void UseAliasConventions(this OpenApiOptions options, ApiDocumentConventions conventions)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(conventions);
        options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
        options.ShouldInclude = static api => api.RelativePath?.StartsWith(ApiPrefix, StringComparison.Ordinal) == true;
        options.CreateSchemaReferenceId = type => SchemaName(type, conventions.SchemaNames);
        options.AddSchemaTransformer(static (schema, context, _) =>
        {
            DescribeNumber(schema);
            DescribeMoney(schema, context.JsonTypeInfo.Type);
            return Task.CompletedTask;
        });
        options.AddOperationTransformer(DescribeOperationAsync);
        options.AddDocumentTransformer((document, _, _) =>
        {
            DescribeDocument(document, conventions);
            return Task.CompletedTask;
        });
    }

    /// <summary>The document of a started host, as OpenAPI 3.1 JSON.</summary>
    public static async Task<string> GenerateJsonAsync(IServiceProvider services, string documentName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var document = await scope.ServiceProvider
            .GetRequiredKeyedService<IOpenApiDocumentProvider>(documentName)
            .GetOpenApiDocumentAsync(cancellationToken)
            .ConfigureAwait(false);
        return await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A page is named after its items: <c>AccountPage</c> for a page of <c>AccountResponse</c>.</summary>
    private static string? SchemaName(JsonTypeInfo type, IReadOnlyDictionary<Type, string> names)
    {
        if (names.TryGetValue(type.Type, out var name))
        {
            return name;
        }

        if (type.Type == typeof(Money))
        {
            return nameof(Money);
        }

        if (type.Type.IsGenericType && type.Type.GetGenericTypeDefinition() == typeof(PageResponse<>))
        {
            var item = type.Type.GetGenericArguments()[0].Name;
            var suffix = Array.Find(ItemSuffixes, s => item.EndsWith(s, StringComparison.Ordinal)) ?? string.Empty;
            return item[..^suffix.Length] + "Page";
        }

        return OpenApiOptions.CreateDefaultSchemaReferenceId(type);
    }

    /// <summary>The converter of <see cref="Money"/> hides its shape from the generator.</summary>
    private static void DescribeMoney(OpenApiSchema schema, Type type)
    {
        if (type != typeof(Money))
        {
            return;
        }

        var properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        properties["amount"] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Pattern = Money.AmountPattern,
            Description = "Decimal amount as text, never a JSON number."
        };
        properties["currency"] = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[A-Z]{3}$", Description = "ISO 4217 code." };
        schema.Type = JsonSchemaType.Object;
        schema.Properties = properties;
        schema.Required = new HashSet<string>(StringComparer.Ordinal) { "amount", "currency" };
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

    private static void DescribeDocument(OpenApiDocument document, ApiDocumentConventions conventions)
    {
        document.Info = new OpenApiInfo { Title = conventions.Title, Version = "v1" };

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
            ProblemCatalogue.Slugs([.. conventions.ProblemSlugs])));
        document.AddComponent(MessageKeySchema, Enumeration(
            "Every message key of a problem or a field error; the client translates it.",
            ProblemCatalogue.Keys([.. conventions.MessageKeys])));
        document.AddComponent(FieldErrorSchema, FieldError(document));
        document.AddComponent(ProblemSchema, Problem(document, conventions));
    }

    private static OpenApiSchema Problem(OpenApiDocument document, ApiDocumentConventions conventions)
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
        conventions.AddProblemMembers?.Invoke(properties);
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
                MaxLength = parameter.Maximum,
                Enum = parameter.Allowed?.Select(static value => (JsonNode)JsonValue.Create(value)).ToList()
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
