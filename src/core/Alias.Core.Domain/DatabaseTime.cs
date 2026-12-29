namespace Alias.Core.Domain;

/// <summary>Instants as PostgreSQL stores them.</summary>
public static class DatabaseTime
{
    /// <summary>
    /// Cut to microseconds, the precision of <c>timestamptz</c>: without this the answer to a write and a later read of the same
    /// row would differ.
    /// </summary>
    public static DateTimeOffset ToDatabasePrecision(this DateTimeOffset time) =>
        time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond));
}
