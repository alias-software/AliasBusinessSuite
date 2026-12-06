using Alias.Connect.Abstractions.Profiles;
using Alias.Connect.Abstractions.Sources;
using Alias.Connect.Runtime;

namespace Alias.Connect.Tests;

/// <summary>Stored watermark format and connection settings (field ownership overrides).</summary>
public sealed class ChangeMarkerAndSettingsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 1, 8, 0, 0, 123, TimeSpan.FromHours(1));

    [Fact(DisplayName = "AT-M1-19 change marker round trips in UTC and orders like the cursor")]
    public void ChangeMarkerRoundTripsInUtc()
    {
        var marker = ChangeMarker.Format(new ErpChangeCursor(T0, "C0001"));

        Assert.Equal("2026-11-01T07:00:00.1230000+00:00|C0001", marker);
        Assert.Equal(T0, ChangeMarker.ParseTimestamp(marker));
        Assert.Equal(TimeSpan.Zero, ChangeMarker.ParseTimestamp(marker).Offset);
    }

    [Fact(DisplayName = "AT-M1-19 change marker fits the column even for a long external id")]
    public void ChangeMarkerFitsTheColumnEvenForALongExternalId()
    {
        var marker = ChangeMarker.Format(new ErpChangeCursor(T0, new string('x', 200)));

        Assert.True(marker.Length <= ChangeMarker.MaxLength);
        Assert.Equal(T0, ChangeMarker.ParseTimestamp(marker));
    }

    [Theory(DisplayName = "AT-M1-19 unreadable change marker is rejected")]
    [InlineData("")]
    [InlineData("not a date|C0001")]
    [InlineData("2026-11-01|C0001")]
    public void UnreadableChangeMarkerIsRejected(string marker) =>
        Assert.Throws<FormatException>(() => ChangeMarker.ParseTimestamp(marker));

    [Fact(DisplayName = "AT-M1-19 settings override field ownership and keep string settings")]
    public void SettingsOverrideFieldOwnershipAndKeepStringSettings()
    {
        var settings = ConnectionSettings.Parse("""{"fixture":"synthetic-customers-v1","fieldOwnership":{"email":"alias","City":"erp"}}""");

        Assert.Equal("synthetic-customers-v1", settings.Values["fixture"]);
        Assert.False(settings.Values.ContainsKey("fieldOwnership"));
        Assert.Equal(FieldOwner.Alias, settings.Ownership[AccountField.Email]);
        Assert.Equal(FieldOwner.Erp, settings.Ownership[AccountField.City]);

        var mapping = settings.Apply([
            new FieldMapping("email", AccountField.Email, FieldOwner.Erp),
            new FieldMapping("name", AccountField.Name, FieldOwner.Erp),
        ]);
        Assert.Equal([FieldOwner.Alias, FieldOwner.Erp], mapping.Select(m => m.Owner));
    }

    [Theory(DisplayName = "AT-M1-19 invalid settings are rejected")]
    [InlineData("[]")]
    [InlineData("{not json")]
    [InlineData("""{"fieldOwnership":{"creditLimit":"alias"}}""")]
    [InlineData("""{"fieldOwnership":{"email":"customer"}}""")]
    [InlineData("""{"fieldOwnership":["email"]}""")]
    public void InvalidSettingsAreRejected(string json) =>
        Assert.Throws<FormatException>(() => ConnectionSettings.Parse(json));

    [Fact(DisplayName = "AT-M1-19 empty settings are allowed")]
    public void EmptySettingsAreAllowed()
    {
        Assert.Empty(ConnectionSettings.Parse(null).Values);
        Assert.Empty(ConnectionSettings.Parse("  ").Ownership);
    }
}
