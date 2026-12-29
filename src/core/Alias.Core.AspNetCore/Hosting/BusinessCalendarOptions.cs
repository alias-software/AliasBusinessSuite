using System.Diagnostics.CodeAnalysis;

namespace Alias.Core.AspNetCore.Hosting;

/// <summary>Setting <c>Alias:BusinessTimeZone</c>: the time zone of the business date (CRM shared rules §8, TD-05).</summary>
public sealed class BusinessCalendarOptions
{
    public const string Section = "Alias";

    /// <summary>An IANA time zone name.</summary>
    public string BusinessTimeZone { get; set; } = "Africa/Casablanca";

    internal bool IsValid() => TryFindZone(out _);

    internal TimeZoneInfo Zone() =>
        TryFindZone(out var zone) ? zone : throw new InvalidOperationException("Alias:BusinessTimeZone is not a known time zone.");

    private bool TryFindZone([NotNullWhen(true)] out TimeZoneInfo? zone)
    {
        zone = null;
        return !string.IsNullOrWhiteSpace(BusinessTimeZone) && TimeZoneInfo.TryFindSystemTimeZoneById(BusinessTimeZone, out zone);
    }
}
