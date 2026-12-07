using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Login rate limits (ADR-0005): per client IP through the rate-limiting middleware (policy
/// <see cref="AliasSession.LoginRateLimitPolicy"/>), and per account in the login handler (<see cref="LoginAccountRateLimiter"/>,
/// the account name is only known once the body is read). Both answer 429 problem details with <c>Retry-After</c>; the
/// per-account limit applies to unknown names too, so it reveals nothing. Lockout (5 failures → 15 min) is separate.
/// Behind a reverse proxy the forwarded client address must be configured (deployment, ADR-0011).
/// </summary>
internal static class LoginRateLimiting
{
    /// <summary>Attempts per client IP per window.</summary>
    public const int PerIpLimit = 20;

    /// <summary>Attempts per account name per window (must allow the 5 failures that trigger lockout, and a retry).</summary>
    public const int PerAccountLimit = 10;

    public static readonly TimeSpan PerIpWindow = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan PerAccountWindow = TimeSpan.FromMinutes(5);

    public static void Configure(RateLimiterOptions options)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = static async (context, _) =>
        {
            SetRetryAfter(context.HttpContext, context.Lease);
            await Problems.WriteAsync(context.HttpContext, Problems.TooManyRequests()).ConfigureAwait(false);
        };
        options.AddPolicy(AliasSession.LoginRateLimitPolicy, static http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            static _ => new FixedWindowRateLimiterOptions { PermitLimit = PerIpLimit, Window = PerIpWindow, QueueLimit = 0 }));
    }

    public static void SetRetryAfter(HttpContext http, RateLimitLease lease)
    {
        if (lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }
    }
}

/// <summary>Per-account login limiter (singleton). Keys are the normalised user name, bounded in length.</summary>
internal sealed class LoginAccountRateLimiter : IDisposable
{
    private const int MaxKeyLength = 256;

    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(
        static key => RateLimitPartition.GetFixedWindowLimiter(
            key,
            static _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = LoginRateLimiting.PerAccountLimit,
                Window = LoginRateLimiting.PerAccountWindow,
                QueueLimit = 0,
            }),
        StringComparer.Ordinal);

    /// <summary>Takes one attempt for the account; the lease says whether it is allowed (dispose it).</summary>
    public RateLimitLease Acquire(string normalizedUserName)
    {
        ArgumentNullException.ThrowIfNull(normalizedUserName);
        var key = normalizedUserName.Length <= MaxKeyLength ? normalizedUserName : normalizedUserName[..MaxKeyLength];
        return _limiter.AttemptAcquire(key);
    }

    public void Dispose() => _limiter.Dispose();
}
