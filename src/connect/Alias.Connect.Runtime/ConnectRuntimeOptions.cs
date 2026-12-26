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
    /// How far after "now" a record's change timestamp may be (ERP clock skew). Later records are dead lettered and the
    /// watermark never moves past now + this tolerance (review F2).
    /// </summary>
    public TimeSpan FutureChangeTolerance { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Records after which a run stops at the next page boundary; the next run continues from the watermark (review F4).
    /// A run never stops inside a group of records sharing the watermark timestamp, so that it always makes progress.
    /// </summary>
    public int MaxRecordsPerRun { get; set; } = 10_000;

    /// <summary>Run duration after which a run stops at the next page boundary (same progress rule as above).</summary>
    public TimeSpan MaxRunDuration { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>A record with more fields is dead lettered without its fields (review F4).</summary>
    public int MaxFieldsPerRecord { get; set; } = 200;

    /// <summary>Serialised dead-letter payload size (characters); above it a minimal payload is stored (review F4).</summary>
    public int MaxDeadLetterPayloadLength { get; set; } = 65_536;

    /// <summary>
    /// How long a statement of a run waits for a lock (<c>lock_timeout</c> of every runtime transaction, review F8). While a
    /// page is applied, a timeout fails the page; before the run exists, the start is unavailable.
    /// </summary>
    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long one statement of a run may take (<c>statement_timeout</c>), with the same effect.</summary>
    public TimeSpan StatementTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Fails fast on unbounded or inconsistent settings. The lease must outlive one fully retried adapter call, otherwise
    /// a healthy but slow run would lose its lease to the next start; so must a single database wait.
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
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(LockTimeout, TimeSpan.Zero, nameof(LockTimeout));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(LockTimeout, LeaseDuration, nameof(LockTimeout));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(StatementTimeout, TimeSpan.Zero, nameof(StatementTimeout));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(StatementTimeout, LeaseDuration, nameof(StatementTimeout));
        ArgumentOutOfRangeException.ThrowIfLessThan(FutureChangeTolerance, TimeSpan.Zero, nameof(FutureChangeTolerance));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(FutureChangeTolerance, TimeSpan.FromHours(1), nameof(FutureChangeTolerance));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxRecordsPerRun, PageSize, nameof(MaxRecordsPerRun));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxRecordsPerRun, 1_000_000, nameof(MaxRecordsPerRun));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(MaxRunDuration, TimeSpan.Zero, nameof(MaxRunDuration));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxRunDuration, TimeSpan.FromHours(24), nameof(MaxRunDuration));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxFieldsPerRecord, 1, nameof(MaxFieldsPerRecord));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxFieldsPerRecord, 10_000, nameof(MaxFieldsPerRecord));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxDeadLetterPayloadLength, 4096, nameof(MaxDeadLetterPayloadLength));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxDeadLetterPayloadLength, 1_048_576, nameof(MaxDeadLetterPayloadLength));
    }
}
