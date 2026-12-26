using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// One in-process instance of the real CRM host (<c>Program</c>) on a real PostgreSQL database. A "restart" (AT-M1-21)
/// is a second instance on the same database. Optional test services (e.g. a manual <see cref="TimeProvider"/>) replace
/// the host's registrations after the host configured its own.
/// </summary>
internal sealed class CrmHost : WebApplicationFactory<Program>
{
    private readonly string? _appConnectionString;

    private readonly Action<IServiceCollection>? _testServices;

    private readonly IReadOnlyDictionary<string, string>? _settings;

    /// <param name="appConnectionString">Value of <c>ConnectionStrings:AliasApp</c>; null = not configured.</param>
    /// <param name="testServices">Service overrides applied after the host's own registrations.</param>
    /// <param name="settings">Additional host settings (e.g. T04 flood-control limits), applied with <c>UseSetting</c>.</param>
    public CrmHost(
        string? appConnectionString,
        Action<IServiceCollection>? testServices = null,
        IReadOnlyDictionary<string, string>? settings = null)
    {
        _appConnectionString = appConnectionString;
        _testServices = testServices;
        _settings = settings;
    }

    /// <summary>A client with its own cookie jar and its own remote IP address.</summary>
    public ApiClient NewClient() => ApiClient.For(this);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Always set explicitly (empty = missing), so an ambient environment variable can never leak into a test.
        builder.UseSetting(T03Contract.AppConnectionStringKey, _appConnectionString ?? string.Empty);
        foreach (var (key, value) in _settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }
        if (_testServices is not null)
        {
            builder.ConfigureTestServices(_testServices);
        }
    }
}

/// <summary>A clock the test moves by hand (sliding / absolute session lifetime). Starts at the real current time.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly Lock _gate = new();

    private DateTimeOffset _now;

    public ManualTimeProvider(DateTimeOffset start)
    {
        _now = start;
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public void Advance(TimeSpan by)
    {
        lock (_gate)
        {
            _now = _now.Add(by);
        }
    }
}
