using System.Net;
using Alias.Connect.Abstractions.Adapters;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// F9 / ADR-0014 rule 6 (T06b brief item 7): the host registers the mock ERP adapter only in Development, Test or Demo and
/// only with the flag; the flag in any other environment refuses the start. No test services: the host's own composition.
/// </summary>
public sealed class MockAdapterGatingTests
{
    private readonly PostgresFixture _db;

    public MockAdapterGatingTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-11 F9 with the flag the mock adapter is registered in Development, Test and Demo")]
    [InlineData("Development")]
    [InlineData("Test")]
    [InlineData("Demo")]
    public async Task FlagRegistersTheMock(string environment)
    {
        await using var host = Host(environment, "true");

        Assert.Equal("mock", Assert.Single(AdapterTypes(host)));
    }

    [Theory(DisplayName = "AT-M1-11 F9 without the flag the host starts without the mock adapter")]
    [InlineData("Development", null)]
    [InlineData("Demo", "false")]
    [InlineData("Production", null)]
    [InlineData("Production", "false")]
    public async Task WithoutFlagTheHostStartsWithoutTheMock(string environment, string? flag)
    {
        await using var host = Host(environment, flag);
        using var client = host.NewClient();

        using var live = await client.SendAsync(HttpMethod.Get, "/health/live");

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(environment, host.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        Assert.DoesNotContain("mock", AdapterTypes(host));
    }

    [Theory(DisplayName = "AT-M1-11 F9 the mock flag outside Development, Test and Demo refuses the start, names the key and leaks no connection string")]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Recette")]
    public async Task FlagElsewhereRefusesTheStart(string environment)
    {
        await using var host = Host(environment, "true");

        var exception = Record.Exception(() => host.Services);

        Assert.True(exception is not null, $"the host started in {environment} with the mock ERP adapter enabled");
        Assert.Contains(T06bContract.Settings.MockEnabled, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(_db.Passwords.App, exception.ToString(), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-19 F8 the host refuses to start with a lock or statement timeout that is not shorter than the lease")]
    [InlineData("LockTimeout")]
    [InlineData("StatementTimeout")]
    public async Task TimeoutNotShorterThanTheLeaseRefusesTheStart(string option)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        settings.Add(T06bContract.Settings.Runtime + ":LeaseDuration", "00:05:00");
        settings.Add(T06bContract.Settings.Runtime + ":" + option, "00:05:00");
        await using var host = new CrmHost(_db.App(), settings: settings);

        var exception = Record.Exception(() => host.Services);

        Assert.True(exception is not null, $"the host started with {option} equal to the lease");
        Assert.Contains(option, exception.ToString(), StringComparison.Ordinal);
    }

    private static List<string> AdapterTypes(CrmHost host)
    {
        using var scope = host.Services.CreateScope();
        return scope.ServiceProvider.GetServices<IErpAdapter>().Select(a => a.AdapterType).ToList();
    }

    private CrmHost Host(string environment, string? flag)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        settings.Add("environment", environment);
        if (flag is not null)
        {
            settings.Add(T06bContract.Settings.MockEnabled, flag);
        }

        return new CrmHost(_db.App(), settings: settings);
    }
}
