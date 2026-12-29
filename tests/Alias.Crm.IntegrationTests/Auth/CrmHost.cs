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

    /// <summary>
    /// Why the host refuses to start with this connection string and these settings, or null when it starts. Every test that
    /// expects a refused start uses this, never <c>Services</c>, <c>Server</c> or <see cref="NewClient"/>, which may answer
    /// <see cref="ObjectDisposedException"/> instead (see <see cref="HostStart"/>). This instance stays unstarted.
    /// </summary>
    public Task<Exception?> StartRefusalAsync() => _testServices is null
        ? HostStart.RefusalAsync(Settings())
        : throw new InvalidOperationException("A refused start is observed on the host's own services.");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (key, value) in Settings())
        {
            builder.UseSetting(key, value);
        }
        if (_testServices is not null)
        {
            builder.ConfigureTestServices(_testServices);
        }
    }

    private Dictionary<string, string> Settings()
    {
        // Always set explicitly (empty = missing), so an ambient environment variable can never leak into a test.
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        all[AuthContract.AppConnectionStringKey] = _appConnectionString ?? string.Empty;
        foreach (var (key, value) in _settings ?? new Dictionary<string, string>())
        {
            all[key] = value;
        }

        return all;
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
