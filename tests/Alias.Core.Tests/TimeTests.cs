using Alias.Core.AspNetCore.Hosting;
using Alias.Core.Domain;

namespace Alias.Core.Tests;

/// <summary>Instants as the database stores them, and the business date (CRM shared rules §8, TD-05).</summary>
public sealed class TimeTests
{
    [Fact(DisplayName = "M2 F1 an instant is cut to microseconds and keeps its offset")]
    public void CutsToMicroseconds()
    {
        var time = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.FromHours(1)).AddTicks(12_345_679);

        var stored = time.ToDatabasePrecision();

        Assert.Equal(time.AddTicks(-9), stored);
        Assert.Equal(time.Offset, stored.Offset);
        Assert.Equal(stored, stored.ToDatabasePrecision());
    }

    // Morocco: UTC+1, and UTC during Ramadan (in 2027: 7 February to 14 March).
    [Theory(DisplayName = "M2 F1 the business date changes at midnight of the configured zone, Ramadan included")]
    [InlineData("2026-12-31T22:59:59Z", "2026-12-31")]
    [InlineData("2026-12-31T23:00:00Z", "2027-01-01")]
    [InlineData("2027-02-20T23:30:00Z", "2027-02-20")]
    [InlineData("2027-02-21T00:00:00Z", "2027-02-21")]
    public void BusinessDate(string now, string expected)
    {
        var instant = DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture);
        var calendar = new BusinessCalendar(new FixedTime(instant), new BusinessCalendarOptions().Zone());

        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), calendar.Today);
    }

    [Theory(DisplayName = "M2 F1 an unknown or empty business time zone is refused")]
    [InlineData("Africa/Casablanca", true)]
    [InlineData("Europe/Paris", true)]
    [InlineData("Africa/Nowhere", false)]
    [InlineData("", false)]
    public void ValidatesZone(string zone, bool valid)
    {
        Assert.Equal(valid, new BusinessCalendarOptions { BusinessTimeZone = zone }.IsValid());
    }

    private sealed class FixedTime : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedTime(DateTimeOffset now)
        {
            _now = now;
        }

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
