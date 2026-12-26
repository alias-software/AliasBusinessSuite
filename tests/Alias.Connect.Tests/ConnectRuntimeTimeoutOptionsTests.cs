using Alias.Connect.Runtime;

namespace Alias.Connect.Tests;

/// <summary>
/// T06a security review F8 (T06b brief item 4): <c>LockTimeout</c> and <c>StatementTimeout</c> of
/// <see cref="ConnectRuntimeOptions"/>, their defaults and their bounds. Read by reflection until the properties exist.
/// </summary>
public sealed class ConnectRuntimeTimeoutOptionsTests
{
    [Theory(DisplayName = "AT-M1-19 F8 the database timeouts of a run have bounded defaults")]
    [InlineData("LockTimeout", 5)]
    [InlineData("StatementTimeout", 30)]
    public void DefaultsAreBounded(string option, int seconds)
    {
        var options = new ConnectRuntimeOptions();

        Assert.Equal(TimeSpan.FromSeconds(seconds), Property(option).GetValue(options));
        options.Validate();
    }

    [Theory(DisplayName = "AT-M1-19 F8 a database timeout must be positive and shorter than the lease")]
    [InlineData("LockTimeout")]
    [InlineData("StatementTimeout")]
    public void TimeoutMustBePositiveAndShorterThanTheLease(string option)
    {
        var lease = new ConnectRuntimeOptions().LeaseDuration;
        foreach (var invalid in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-1), lease, lease + TimeSpan.FromSeconds(1) })
        {
            var options = With(option, invalid);
            Assert.Throws<ArgumentOutOfRangeException>(options.Validate);
        }

        With(option, lease - TimeSpan.FromSeconds(1)).Validate();
    }

    private static ConnectRuntimeOptions With(string option, TimeSpan value)
    {
        var options = new ConnectRuntimeOptions();
        Property(option).SetValue(options, value);
        return options;
    }

    private static System.Reflection.PropertyInfo Property(string name)
    {
        var property = typeof(ConnectRuntimeOptions).GetProperty(name);
        Assert.True(property is not null && property.PropertyType == typeof(TimeSpan), $"ConnectRuntimeOptions.{name} (TimeSpan) does not exist");
        return property!;
    }
}
