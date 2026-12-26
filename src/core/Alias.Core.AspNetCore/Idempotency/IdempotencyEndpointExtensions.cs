using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Core.AspNetCore.Idempotency;

/// <summary>Endpoint metadata: the endpoint accepts an <c>Idempotency-Key</c> for this operation.</summary>
public sealed class IdempotentOperationMetadata
{
    public IdempotentOperationMetadata(string operation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        Operation = operation;
    }

    /// <summary>Stable operation name, e.g. <c>crm.accounts.create</c>: part of the key's scope.</summary>
    public string Operation { get; }
}

/// <summary>Idempotent writes (ADR-0008, T05 brief item 5), opted in per endpoint.</summary>
public static class IdempotencyEndpointExtensions
{
    public const string HeaderName = "Idempotency-Key";

    public const int MaxKeyLength = 200;

    /// <summary>Time to store the response and commit, or to roll back, once the handler has returned.</summary>
    private static readonly TimeSpan FinishTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Runs the handler in the request's unit of work, with an optional <c>Idempotency-Key</c>.
    /// <list type="bullet">
    /// <item><b>The filter owns the transaction</b>, with or without a key: the handler must not begin or commit one. A 2xx
    /// result commits; any other result, and any exception, rolls back everything the handler wrote.</item>
    /// <item><b>With a key</b>, the record and the stored response commit with the write. A repeated request gets the stored
    /// response without running the handler; a different one gets 422; a duplicate in flight gets 409 with
    /// <c>Retry-After</c>. Only 2xx is stored, so a failed request releases its key.</item>
    /// <item>Being an endpoint filter, it never sees a request refused before the endpoint (401, 403, antiforgery,
    /// company header, rate limit), so nothing is stored for those (T08 S5).</item>
    /// <item><b>A client that disconnects does not undo a finished write</b>: once the handler has returned, the record is
    /// stored and committed on a server-side timeout. A handler cancelled by the disconnect still rolls back.</item>
    /// </list>
    /// Requires a permission policy (an active company). Call after <c>WithJsonBody</c> when the endpoint has a body.
    /// </summary>
    public static RouteHandlerBuilder WithIdempotentWrite(this RouteHandlerBuilder builder, string operation)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .WithMetadata(new IdempotentOperationMetadata(operation))
            .AddEndpointFilter((context, next) => InvokeAsync(context, next, operation));
    }

    private static async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next, string operation)
    {
        var http = context.HttpContext;
        var services = http.RequestServices;
        if (services.GetRequiredService<ICompanyContext>().CompanyId is not { } companyId || http.User.FindUserId() is not { } userId)
        {
            return Problems.Forbidden();
        }

        if (!TryReadKey(http.Request, out var key))
        {
            return Problems.ValidationFailed(new ProblemFieldError(HeaderName, MessageKeys.ValidationIdempotencyKey));
        }

        byte[]? fingerprint = null;
        if (key is not null && (fingerprint = Fingerprint(http)) is null)
        {
            return Problems.MalformedBody();
        }

        var unitOfWork = services.GetRequiredService<RequestUnitOfWork>();
        var requestAborted = http.RequestAborted;

        // No catch: on an exception the transaction is rolled back when the request scope ends.
        await unitOfWork.BeginAsync(requestAborted).ConfigureAwait(false);
        IdempotencyClaim? claim = null;
        var claims = services.GetRequiredService<IdempotencyClaims>();
        if (key is not null && fingerprint is not null)
        {
            claim = await claims.ClaimAsync(http, new IdempotencyScope(companyId, userId, operation, key), fingerprint).ConfigureAwait(false);
            if (claim.Answer is not null)
            {
                await unitOfWork.RollbackAsync(requestAborted).ConfigureAwait(false);
                return claim.Answer;
            }
        }

        var result = await next(context).ConfigureAwait(false);

        // From here on the outcome is decided: it no longer depends on the client (T05 review M-1).
        using var finish = new CancellationTokenSource(FinishTimeout);
        if (!StoredResponse.IsSuccess(result))
        {
            await unitOfWork.RollbackAsync(finish.Token).ConfigureAwait(false);
            return result;
        }

        if (claim?.Record is { } record)
        {
            var response = await StoredResponse.CaptureAsync(http, (IResult)result!, finish.Token).ConfigureAwait(false);
            await claims.CompleteAsync(record, response, finish.Token).ConfigureAwait(false);
            result = response;
        }

        await unitOfWork.CommitAsync(finish.Token).ConfigureAwait(false);
        return result;
    }

    /// <summary>The header is optional (null key); when present it is one value of 1–200 visible ASCII characters.</summary>
    internal static bool TryReadKey(HttpRequest request, out string? key)
    {
        key = null;
        if (!request.Headers.TryGetValue(HeaderName, out var values))
        {
            return true;
        }

        if (values.Count != 1
            || values[0] is not { Length: > 0 and <= MaxKeyLength } value
            || value.Any(static c => c is < '!' or > '~'))
        {
            return false;
        }

        key = value;
        return true;
    }

    /// <summary>
    /// Null (answered as a malformed body) when the body cannot be canonicalised, or when a body is sent to an endpoint that
    /// declares none: it would otherwise be ignored and left out of the fingerprint.
    /// </summary>
    private static byte[]? Fingerprint(HttpContext http)
    {
        var body = http.Features.Get<JsonRequestBody>();
        if (body is null && http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true && http.Request.ContentLength != 0)
        {
            return null;
        }

        var template = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText
            ?? throw new InvalidOperationException("An idempotent endpoint must have a route pattern.");
        return RequestFingerprint.Compute(http.Request.Method, template, http.Request.RouteValues, body?.Root);
    }
}
