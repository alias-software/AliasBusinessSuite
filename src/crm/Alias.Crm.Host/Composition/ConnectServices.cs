using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Abstractions.Credentials;
using Alias.Connect.Runtime;
using Alias.Connect.Runtime.Audit;
using Alias.Crm.Connect;
using Alias.Crm.Host.Connect;
using Microsoft.Extensions.Options;

namespace Alias.Crm.Host.Composition;

/// <summary>
/// Registers the Connect runtime. The runner, the CRM port and the audit port are scoped: their contexts carry the company
/// of the request that owns them (security gate F-10).
/// </summary>
internal static class ConnectServices
{
    private const string RuntimeSection = "Connect:Runtime";

    private const string MaxRunDurationKey = RuntimeSection + ":" + nameof(ConnectRuntimeOptions.MaxRunDuration);

    public static IServiceCollection AddConnectRuntime(this IServiceCollection services)
    {
        services.AddOptions<ConnectRuntimeOptions>()
            .BindConfiguration(RuntimeSection)
            .PostConfigure<IConfiguration, IOptions<SyncRunHostOptions>>(static (runtime, configuration, host) =>
            {
                // Unless configured, a run stops at a page boundary well before the host's bound would interrupt it.
                if (string.IsNullOrEmpty(configuration[MaxRunDurationKey]))
                {
                    runtime.MaxRunDuration = host.Value.MaxDuration * 0.8;
                }
            })
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ConnectRuntimeOptions>, RuntimeOptionsValidator>();
        services.AddSingleton(static sp => sp.GetRequiredService<IOptions<ConnectRuntimeOptions>>().Value);
        services.AddOptions<SyncRunHostOptions>().BindConfiguration(SyncRunHostOptions.Section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SyncRunHostOptions>, SyncRunHostOptionsValidator>();
        services.AddSingleton<SyncRunSlots>();
        services.AddSingleton<ICredentialResolver>(CredentialResolver.FromEnvironment());
        services.AddScoped<IConnectAuditPort, ConnectAuditPort>();
        services.AddScoped<IAccountUpsertPort, CrmAccountUpsertPort>();
        services.AddScoped<SyncRunner>();
        return services;
    }

    /// <summary>Reports the runtime's own bounds, and a run duration the host would cut short, as a start-up refusal.</summary>
    private sealed class RuntimeOptionsValidator : IValidateOptions<ConnectRuntimeOptions>
    {
        private readonly IOptions<SyncRunHostOptions> _host;

        public RuntimeOptionsValidator(IOptions<SyncRunHostOptions> host)
        {
            _host = host;
        }

        public ValidateOptionsResult Validate(string? name, ConnectRuntimeOptions options)
        {
            try
            {
                options.Validate();
                return options.MaxRunDuration < _host.Value.MaxDuration
                    ? ValidateOptionsResult.Success
                    : ValidateOptionsResult.Fail(MaxRunDurationKey + " must be shorter than " + SyncRunHostOptions.Section
                        + ":MaxDuration, otherwise runs are interrupted instead of stopping between two pages.");
            }
            catch (ArgumentOutOfRangeException exception)
            {
                return ValidateOptionsResult.Fail(RuntimeSection + ": " + exception.Message);
            }
        }
    }
}
