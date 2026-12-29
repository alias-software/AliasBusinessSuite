namespace Alias.Core.Domain;

/// <summary>
/// The business date (CRM shared rules §8, TD-05): "today" for overdue tasks, issue dates and quote years, in the one time
/// zone of the deployment. Instants stay in UTC everywhere else.
/// </summary>
public sealed class BusinessCalendar
{
    private readonly TimeProvider _time;

    private readonly TimeZoneInfo _zone;

    public BusinessCalendar(TimeProvider time, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(zone);
        _time = time;
        _zone = zone;
    }

    /// <summary>The current business date.</summary>
    public DateOnly Today => DateOf(_time.GetUtcNow());

    /// <summary>The business date of an instant.</summary>
    public DateOnly DateOf(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, _zone).DateTime);
}
