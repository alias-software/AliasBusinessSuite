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

/// <summary>
/// JSON bodies read by an endpoint filter instead of framework binding, for three reasons: a request that is not JSON must
/// get 415 (with an accepted content type declared, routing would answer from an endpoint without authorization metadata,
/// which the deny-by-default fallback policy turns into 403); a malformed body must get the pinned problem; and the
/// idempotency fingerprint needs the parsed document.
/// </summary>
public static class JsonBodyEndpointExtensions
{
    /// <summary>Largest accepted body in bytes (well above any M1 command).</summary>
    public const int MaxBodyBytes = 64 * 1024;

    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// Reads the body as <typeparamref name="TBody"/> before the handler (<see cref="JsonRequestBody.Of{TBody}"/>). Not JSON
    /// or not UTF-8 → 415; oversized, unreadable, invalid JSON, or a member of the wrong JSON type → 400
    /// <c>validation.malformed_body</c>. Unknown members are ignored.
    /// </summary>
    public static RouteHandlerBuilder WithJsonBody<TBody>(this RouteHandlerBuilder builder)
        where TBody : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .WithMetadata(new JsonBodyMetadata(typeof(TBody)))
            .AddEndpointFilter(static async (context, next) =>
            {
                var http = context.HttpContext;
                if (!IsUtf8Json(http.Request))
                {
                    return Problems.UnsupportedMediaType();
                }

                if (await ReadAsync(http.Request).ConfigureAwait(false) is not { } bytes || Parse(bytes) is not { } document)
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

    /// <summary>At most <see cref="MaxBodyBytes"/> bytes, whatever the server's own limit; null when larger or unreadable.</summary>
    private static async Task<ReadOnlyMemory<byte>?> ReadAsync(HttpRequest request)
    {
        if (request.ContentLength > MaxBodyBytes)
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
                if (body.Length + read > MaxBodyBytes)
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
