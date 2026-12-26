using Alias.Connect.Runtime;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>Start-up checks of the sync run limits (T06b, reviews CR-1, CR-3 and SEC-1).</summary>
public sealed class SyncRunHostOptionsTests
{
    private const string Runs = "Connect:SyncRuns:";

    private readonly PostgresFixture _db;

    public SyncRunHostOptionsTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-19 the host refuses to start when sync runs could exhaust the pool, and names the setting but not the connection string")]
    [InlineData(29, null, null, false)]
    [InlineData(30, null, null, true)]
    [InlineData(13, "2", "1", false)]
    [InlineData(14, "2", "1", true)]
    [InlineData(100, "46", "5", false)]
    public async Task PoolMustCoverTheLimit(int poolSize, string? perHost, string? perCompany, bool starts)
    {
        var app = new NpgsqlConnectionStringBuilder(_db.App()) { Pooling = true, MaxPoolSize = poolSize };
        await using var host = Host(app.ConnectionString, ("MaxConcurrent", perHost), ("MaxConcurrentPerCompany", perCompany));

        var exception = Record.Exception(() => host.Services);

        if (starts)
        {
            Assert.Null(exception);
            return;
        }

        Assert.NotNull(exception);
        var text = exception.ToString();
        Assert.Contains(Runs + "MaxConcurrent", text, StringComparison.Ordinal);
        Assert.Contains("Maximum Pool Size", text, StringComparison.Ordinal);
        Assert.DoesNotContain(_db.Passwords.App, text, StringComparison.Ordinal);
        Assert.DoesNotContain(app.Host!, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Username", text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory(DisplayName = "AT-M1-19 the host refuses to start unless the company limit is at least 1 and below the host limit")]
    [InlineData("2", "2")]
    [InlineData("2", "3")]
    [InlineData("2", "0")]
    [InlineData("1", "1")]
    public async Task CompanyLimitMustBeBelowTheHostLimit(string perHost, string perCompany)
    {
        await using var host = Host(_db.App(), ("MaxConcurrent", perHost), ("MaxConcurrentPerCompany", perCompany));

        var exception = Record.Exception(() => host.Services);

        Assert.NotNull(exception);
        Assert.Contains(Runs + "MaxConcurrentPerCompany", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-19 the host refuses a run duration that is not shorter than its own bound")]
    [InlineData("00:05:00", false)]
    [InlineData("00:30:00", false)]
    [InlineData("00:04:59", true)]
    public async Task RunDurationMustBeShorterThanTheBound(string runDuration, bool starts)
    {
        await using var host = Host(_db.App(), ("../MaxRunDuration", runDuration));

        var exception = Record.Exception(() => host.Services);

        Assert.Equal(starts, exception is null);
        if (exception is not null)
        {
            Assert.Contains("Connect:Runtime:MaxRunDuration", exception.ToString(), StringComparison.Ordinal);
        }
    }

    [Theory(DisplayName = "AT-M1-19 the default run duration follows the host's bound")]
    [InlineData(null, 240)]
    [InlineData("00:00:10", 8)]
    public async Task DefaultRunDurationIsShorterThanTheBound(string? maxDuration, int seconds)
    {
        await using var host = Host(_db.App(), ("MaxDuration", maxDuration));

        Assert.Equal(TimeSpan.FromSeconds(seconds), host.Services.GetRequiredService<ConnectRuntimeOptions>().MaxRunDuration);
    }

    private static CrmHost Host(string connectionString, params (string Name, string? Value)[] options)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in options)
        {
            if (value is not null)
            {
                settings.Add(name.StartsWith("../", StringComparison.Ordinal) ? "Connect:Runtime:" + name[3..] : Runs + name, value);
            }
        }

        return new CrmHost(connectionString, settings: settings);
    }
}
