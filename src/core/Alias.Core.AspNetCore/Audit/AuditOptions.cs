using System.Net;
using System.Net.Sockets;

namespace Alias.Core.AspNetCore.Audit;

/// <summary>
/// Client-IP rule of audit rows (D-12 interim rule, owner confirmation pending, T04 brief item 4), configuration section
/// <c>Alias:Audit:ClientIp</c>. The address comes only from <c>HttpContext.Connection.RemoteIpAddress</c>; it reflects
/// <c>X-Forwarded-For</c> only once forwarded headers with known proxies are configured at deployment (ADR-0011).
/// </summary>
public sealed class AuditClientIpOptions
{
    public const string Section = "Alias:Audit:ClientIp";

    /// <summary>False: no client IP is stored (open question 2, option b).</summary>
    public bool Store { get; set; } = true;

    /// <summary>Kept prefix of an IPv4 address (default /24: the last octet is zeroed).</summary>
    public int Ipv4PrefixLength { get; set; } = 24;

    /// <summary>Kept prefix of an IPv6 address (default /48).</summary>
    public int Ipv6PrefixLength { get; set; } = 48;

    internal bool IsValid() => Ipv4PrefixLength is >= 0 and <= 32 && Ipv6PrefixLength is >= 0 and <= 128;
}

/// <summary>
/// Denial-audit flood control (T03 security review S-05, T04 brief item 5), configuration section
/// <c>Alias:Audit:DenialFloodControl</c>. In-memory state of one host process (not shared between hosts).
/// </summary>
public sealed class DenialFloodControlOptions
{
    public const string Section = "Alias:Audit:DenialFloodControl";

    /// <summary>Denial rows per key per window.</summary>
    public int PermitLimit { get; set; } = 10;

    /// <summary>Fixed window length.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Per-key partitions kept at most in each pool (authenticated and system actors; anonymous actors); further keys of a
    /// full pool share one limiter per action.
    /// </summary>
    public int MaxPartitions { get; set; } = 10_000;

    /// <summary>
    /// Per-key partitions one actor may hold (across companies); further keys of that actor share one limiter per action
    /// without company, so one principal cannot exhaust <see cref="MaxPartitions"/>.
    /// </summary>
    public int MaxPartitionsPerActor { get; set; } = 16;

    /// <summary>
    /// Kept prefix of an anonymous IPv6 client address in its flood-control key (default /32, wider than the stored /48, so
    /// rotating addresses inside an ISP allocation does not create new keys; security review round 2 F-02). IPv4 keys use
    /// the stored prefix (<see cref="AuditClientIpOptions.Ipv4PrefixLength"/>).
    /// </summary>
    public int AnonymousIpv6PrefixLength { get; set; } = 32;

    /// <summary>Validation message (names every constraint, code review round 2 N-1).</summary>
    internal const string ValidationMessage =
        "Alias:Audit:DenialFloodControl needs PermitLimit >= 1, Window > 0, MaxPartitions >= 1, MaxPartitionsPerActor >= 1 "
        + "and AnonymousIpv6PrefixLength 0-128.";

    internal bool IsValid() => PermitLimit >= 1 && Window > TimeSpan.Zero && MaxPartitions >= 1 && MaxPartitionsPerActor >= 1
        && AnonymousIpv6PrefixLength is >= 0 and <= 128;
}

/// <summary>Truncation of a client address for storage (interim rule D-12).</summary>
internal static class ClientIpTruncation
{
    /// <summary>
    /// The network prefix of <paramref name="address"/>, host bits zeroed, as text (<c>a.b.c.0</c>; IPv6 in its canonical
    /// compressed form without a prefix suffix, e.g. <c>2001:db8:abcd::</c>). An IPv4-mapped IPv6 address is treated as
    /// IPv4; an IPv6 scope id is dropped. Null for a null address.
    /// </summary>
    public static string? Truncate(IPAddress? address, int ipv4PrefixLength = 24, int ipv6PrefixLength = 48)
    {
        if (address is null)
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var prefix = address.AddressFamily == AddressFamily.InterNetwork ? ipv4PrefixLength : ipv6PrefixLength;
        var bytes = address.GetAddressBytes();
        for (var i = 0; i < bytes.Length; i++)
        {
            var keep = Math.Clamp(prefix - (i * 8), 0, 8);
            bytes[i] &= (byte)(0xFF << (8 - keep));
        }

        return new IPAddress(bytes).ToString();
    }
}
