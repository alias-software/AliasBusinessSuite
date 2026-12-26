using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;

namespace Alias.Core.AspNetCore.Idempotency;

/// <summary>
/// The response of an idempotent write as stored and replayed: status, <see cref="ReplayedHeaders"/> and body. The first
/// answer is sent from the same object as every replay, so they are identical.
/// </summary>
internal sealed class StoredResponse : IResult
{
    /// <summary>The only headers stored (never cookies or other per-request headers).</summary>
    private static readonly string[] ReplayedHeaders = { HeaderNames.Location, HeaderNames.ContentType };

    private readonly int _status;

    private readonly Dictionary<string, string> _headers;

    private readonly string? _body;

    private StoredResponse(int status, Dictionary<string, string> headers, string? body)
    {
        _status = status;
        _headers = headers;
        _body = body;
    }

    /// <summary>True when the handler's result has a 2xx status. Handlers must return typed results, whose status is known.</summary>
    public static bool IsSuccess(object? result)
    {
        while (result is INestedHttpResult nested)
        {
            result = nested.Result;
        }

        return result is IStatusCodeHttpResult typed
            ? typed.StatusCode is null or (>= 200 and <= 299)
            : throw new InvalidOperationException("An idempotent endpoint must return a typed result with a status code.");
    }

    /// <summary>
    /// Executes the handler's result into memory; nothing is sent (the transaction is not committed yet). Results write with
    /// <c>RequestAborted</c>, and the framework's JSON writer ignores its cancellation, so a client that is gone would leave a
    /// truncated body: <paramref name="cancellationToken"/> replaces it meanwhile, and its own cancellation always throws.
    /// </summary>
    public static async Task<StoredResponse> CaptureAsync(HttpContext context, IResult result, CancellationToken cancellationToken)
    {
        var response = context.Features.GetRequiredFeature<IHttpResponseBodyFeature>();
        using var buffer = new MemoryStream();
        var requestAborted = context.RequestAborted;
        context.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(buffer));
        context.RequestAborted = cancellationToken;
        try
        {
            await result.ExecuteAsync(context).ConfigureAwait(false);
            await context.Response.CompleteAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
        finally
        {
            context.RequestAborted = requestAborted;
            context.Features.Set(response);
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in ReplayedHeaders)
        {
            if (context.Response.Headers.TryGetValue(name, out var value))
            {
                headers[name] = value.ToString();
            }
        }

        return new StoredResponse(
            context.Response.StatusCode,
            headers,
            buffer.Length == 0 ? null : Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
    }

    public static StoredResponse FromRecord(IdempotencyRecord record, int status)
    {
        var stored = record.ResponseHeaders is null
            ? null
            : JsonSerializer.Deserialize<Dictionary<string, string>>(record.ResponseHeaders);
        return new StoredResponse(
            status,
            new Dictionary<string, string>(stored ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
            record.ResponseBody);
    }

    public void CopyTo(IdempotencyRecord record)
    {
        record.ResponseStatusCode = _status;
        record.ResponseHeaders = JsonSerializer.Serialize(_headers);
        record.ResponseBody = _body;
    }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var response = httpContext.Response;
        response.StatusCode = _status;
        foreach (var name in ReplayedHeaders)
        {
            if (_headers.TryGetValue(name, out var value))
            {
                response.Headers[name] = value;
            }
        }

        if (_body is not null)
        {
            await response.Body.WriteAsync(Encoding.UTF8.GetBytes(_body), httpContext.RequestAborted).ConfigureAwait(false);
        }
    }
}
