using System.Text.Json;
using Alias.Core.AspNetCore.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Alias.Core.AspNetCore.Http;

/// <summary>Endpoint metadata: the endpoint reads a JSON body of <see cref="BodyType"/> (used by the OpenAPI document).</summary>
public sealed class JsonBodyMetadata
{
    public JsonBodyMetadata(Type bodyType)
    {
        ArgumentNullException.ThrowIfNull(bodyType);
        BodyType = bodyType;
    }

    public Type BodyType { get; }
}

/// <summary>The JSON body of the current request, read once by <see cref="JsonBodyEndpointExtensions.WithJsonBody{TBody}"/>.</summary>
public sealed class JsonRequestBody
{
    private readonly object _value;

    internal JsonRequestBody(JsonElement root, object value)
    {
        Root = root;
        _value = value;
    }

    /// <summary>The parsed document, valid until the response ends.</summary>
    internal JsonElement Root { get; }

    /// <summary>The body bound to <typeparamref name="TBody"/>, the type given to <c>WithJsonBody</c>.</summary>
    public static TBody Of<TBody>(HttpContext context)
        where TBody : class
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Features.Get<JsonRequestBody>()?._value as TBody
            ?? throw new InvalidOperationException($"The endpoint was not mapped with WithJsonBody<{typeof(TBody).Name}>().");
    }
}

/// <summary>The body of an update: it carries the version of the record that the caller read (CRM shared rules §6).</summary>
public interface IVersionedBody
{
    /// <summary>Null only when the member is missing; <see cref="JsonBodyEndpointExtensions.WithFullJsonBody{TBody}"/> refuses that.</summary>
    int? Version { get; }
}

/// <summary>
/// JSON bodies read by an endpoint filter instead of framework binding, for three reasons: a request that is not JSON must
/// get 415 (with an accepted content type declared, routing would answer from an endpoint without authorization metadata,
/// which the deny-by-default fallback policy turns into 403); a malformed body must get the pinned problem; and the
/// idempotency fingerprint needs the parsed document.
/// </summary>
public static class JsonBodyEndpointExtensions
{
    /// <summary>Largest accepted body in bytes, unless the endpoint says otherwise.</summary>
    public const int MaxBodyBytes = 64 * 1024;

    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// Reads the body as <typeparamref name="TBody"/> before the handler (<see cref="JsonRequestBody.Of{TBody}"/>). Not JSON
    /// or not UTF-8 → 415; oversized, unreadable, invalid JSON, or a member of the wrong JSON type → 400
    /// <c>validation.malformed_body</c>. Unknown members are ignored.
    /// </summary>
    /// <param name="builder">The endpoint.</param>
    /// <param name="maxBytes">Largest accepted body of this endpoint.</param>
    public static RouteHandlerBuilder WithJsonBody<TBody>(this RouteHandlerBuilder builder, int maxBytes = MaxBodyBytes)
        where TBody : class =>
        ReadBody<TBody>(builder, maxBytes, static (_, _, _) => null);

    /// <summary>
    /// <see cref="WithJsonBody{TBody}"/> for a PUT, which replaces the whole record: every member of <typeparamref name="TBody"/>
    /// must be present, null included, so that a client that does not know a new field cannot erase it. Each absent member is an
    /// error <c>validation.missing_member</c> on its name; a missing or null version is <c>validation.required</c>. Only the
    /// top level is checked.
    /// </summary>
    public static RouteHandlerBuilder WithFullJsonBody<TBody>(this RouteHandlerBuilder builder, int maxBytes = MaxBodyBytes)
        where TBody : class, IVersionedBody =>
        ReadBody<TBody>(builder, maxBytes, static (root, body, options) => MissingMembers(root, body, options));

    /// <summary>The errors of <see cref="WithFullJsonBody{TBody}"/>, in the order of the type's members; null when there is none.</summary>
    internal static ProblemFieldError[]? MissingMembers<TBody>(JsonElement root, TBody body, JsonSerializerOptions options)
        where TBody : class, IVersionedBody
    {
        var comparer = options.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var present = root.EnumerateObject().Select(static member => member.Name).ToHashSet(comparer);
        var version = options.PropertyNamingPolicy?.ConvertName(nameof(IVersionedBody.Version)) ?? nameof(IVersionedBody.Version);
        var errors = options.GetTypeInfo(typeof(TBody)).Properties
            .Select(static property => property.Name)
            .Where(name => !present.Contains(name) && !string.Equals(name, version, StringComparison.Ordinal))
            .Select(static name => new ProblemFieldError(name, RecordMessageKeys.ValidationMissingMember))
            .ToList();
        if (body.Version is null)
        {
            errors.Add(new ProblemFieldError(version, MessageKeys.ValidationRequired));
        }

        return errors.Count == 0 ? null : errors.ToArray();
    }

    private static RouteHandlerBuilder ReadBody<TBody>(
        RouteHandlerBuilder builder,
        int maxBytes,
        Func<JsonElement, TBody, JsonSerializerOptions, ProblemFieldError[]?> check)
        where TBody : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);
        return builder
            .WithMetadata(new JsonBodyMetadata(typeof(TBody)))
            .AddEndpointFilter(async (context, next) =>
            {
                var http = context.HttpContext;
                if (!IsUtf8Json(http.Request))
                {
                    return Problems.UnsupportedMediaType();
                }

                if (await ReadAsync(http.Request, maxBytes).ConfigureAwait(false) is not { } bytes || Parse(bytes) is not { } document)
                {
                    return Problems.MalformedBody();
                }

                http.Response.RegisterForDispose(document);
                var options = http.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
                TBody? value;
                try
                {
                    value = document.RootElement.Deserialize<TBody>(options);
                }
                catch (JsonException)
                {
                    value = null;
                }

                if (value is null)
                {
                    return Problems.MalformedBody();
                }

                if (check(document.RootElement, value, options) is { } errors)
                {
                    return Problems.ValidationFailed(errors);
                }

                http.Features.Set(new JsonRequestBody(document.RootElement, value));
                return await next(context).ConfigureAwait(false);
            });
    }

    /// <summary>JSON is UTF-8 (RFC 8259): a JSON media type with no charset or utf-8.</summary>
    internal static bool IsUtf8Json(HttpRequest request)
    {
        if (!request.HasJsonContentType() || !MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType))
        {
            return false;
        }

        var charset = mediaType.Charset;
        return !charset.HasValue
            || HeaderUtilities.RemoveQuotes(charset).Equals("utf-8", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>At most <paramref name="maxBytes"/> bytes, whatever the server's own limit; null when larger or unreadable.</summary>
    private static async Task<ReadOnlyMemory<byte>?> ReadAsync(HttpRequest request, int maxBytes)
    {
        if (request.ContentLength > maxBytes)
        {
            return null;
        }

        var buffer = new byte[4096];
        var body = new MemoryStream();
        try
        {
            int read;
            while ((read = await request.Body.ReadAsync(buffer, request.HttpContext.RequestAborted).ConfigureAwait(false)) > 0)
            {
                if (body.Length + read > maxBytes)
                {
                    return null;
                }

                body.Write(buffer, 0, read);
            }
        }
        catch (IOException)
        {
            return null;
        }

        return body.GetBuffer().AsMemory(0, (int)body.Length);
    }

    private static JsonDocument? Parse(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            return JsonDocument.Parse(bytes.Span.StartsWith(Utf8ByteOrderMark) ? bytes[Utf8ByteOrderMark.Length..] : bytes);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
