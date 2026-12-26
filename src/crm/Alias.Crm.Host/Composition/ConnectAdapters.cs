using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Adapters.Mock;

namespace Alias.Crm.Host.Composition;

/// <summary>
/// The only file of this host that uses ERP adapter types (ADR-0014 rule 5). The mock adapter (synthetic data, accepts any
/// credential) is registered only in <see cref="MockEnvironments"/> and only with <see cref="MockEnabledKey"/>; the flag in
/// any other environment refuses the start (rule 6, review F9).
/// </summary>
internal static class ConnectAdapters
{
    public const string MockSection = "Connect:Adapters:Mock";

    public const string MockEnabledKey = MockSection + ":Enabled";

    private static readonly string[] MockEnvironments = { "Development", "Test", "Demo" };

    public static IServiceCollection AddConnectAdapters(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<MockAdapterOptions>()
            .BindConfiguration(MockSection)
            .Validate<IHostEnvironment>(
                static (options, host) => !options.Enabled || IsMockEnvironment(host),
                MockEnabledKey + " is true, but the mock ERP adapter is allowed only in the environments Development, Test and Demo. "
                + "Remove the setting.")
            .ValidateOnStart();
        if (IsMockEnvironment(environment) && configuration.GetValue<bool>(MockEnabledKey))
        {
            services.AddSingleton<IErpAdapter>(new MockErpAdapter());
        }

        return services;
    }

    /// <summary>Exact names: an unknown or differently written environment is treated as production.</summary>
    private static bool IsMockEnvironment(IHostEnvironment environment) =>
        MockEnvironments.Contains(environment.EnvironmentName, StringComparer.Ordinal);

    internal sealed class MockAdapterOptions
    {
        public bool Enabled { get; set; }
    }
}
