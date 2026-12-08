namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Security-denial audits are written even if the client disconnects (review L-01): they use their own short timeout
/// instead of <c>HttpContext.RequestAborted</c>.
/// </summary>
internal static class AuditTimeouts
{
    public static readonly TimeSpan Denial = TimeSpan.FromSeconds(10);

    public static CancellationTokenSource ForDenial() => new(Denial);
}
