namespace Alias.Connect.Runtime;

/// <summary>Bounds of a sync run (ADR-0007 "Run records, resilience and security").</summary>
public sealed class ConnectRuntimeOptions
{
    /// <summary>Records requested per page (one transaction per page).</summary>
    public int PageSize { get; set; } = 100;

    /// <summary>Timeout of every adapter call (per attempt).</summary>
    public TimeSpan CallTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Attempts per adapter call for transient errors (ADR-0007: 3).</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>First retry delay; doubled per attempt, plus up to 50 % jitter.</summary>
    public TimeSpan BaseBackoff { get; set; } = TimeSpan.FromMilliseconds(500);

    public TimeSpan MaxBackoff { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Run lease, renewed before every adapter call and in every page transaction.</summary>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Fails fast on unbounded or inconsistent settings. The lease must outlive one fully retried adapter call, otherwise
    /// a healthy but slow run would lose its lease to the next start.
    /// </summary>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(PageSize, 1, nameof(PageSize));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(PageSize, 1000, nameof(PageSize));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxAttempts, 1, nameof(MaxAttempts));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxAttempts, 5, nameof(MaxAttempts));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(CallTimeout, TimeSpan.Zero, nameof(CallTimeout));
        ArgumentOutOfRangeException.ThrowIfLessThan(BaseBackoff, TimeSpan.Zero, nameof(BaseBackoff));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxBackoff, BaseBackoff, nameof(MaxBackoff));
        var worstCall = (CallTimeout * MaxAttempts) + (MaxBackoff * (MaxAttempts - 1));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(LeaseDuration, worstCall, nameof(LeaseDuration));
    }
}
