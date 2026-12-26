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

    public static IServiceCollection AddConnectRuntime(this IServiceCollection services)
    {
        services.AddOptions<ConnectRuntimeOptions>().BindConfiguration(RuntimeSection).ValidateOnStart();
        services.AddSingleton<IValidateOptions<ConnectRuntimeOptions>, RuntimeOptionsValidator>();
        services.AddSingleton(static sp => sp.GetRequiredService<IOptions<ConnectRuntimeOptions>>().Value);
        services.AddOptions<SyncRunHostOptions>()
            .BindConfiguration(SyncRunHostOptions.Section)
            .Validate(static o => o.IsValid(), SyncRunHostOptions.Section + ":MaxDuration must be between 1 s and 1 h.")
            .ValidateOnStart();
        services.AddSingleton<ICredentialResolver>(CredentialResolver.FromEnvironment());
        services.AddScoped<IConnectAuditPort, ConnectAuditPort>();
        services.AddScoped<IAccountUpsertPort, CrmAccountUpsertPort>();
        services.AddScoped<SyncRunner>();
        return services;
    }

    /// <summary>Reports the runtime's own bounds as a start-up refusal that names the setting.</summary>
    private sealed class RuntimeOptionsValidator : IValidateOptions<ConnectRuntimeOptions>
    {
        public ValidateOptionsResult Validate(string? name, ConnectRuntimeOptions options)
        {
            try
            {
                options.Validate();
                return ValidateOptionsResult.Success;
            }
            catch (ArgumentOutOfRangeException exception)
            {
                return ValidateOptionsResult.Fail(RuntimeSection + ": " + exception.Message);
            }
        }
    }
}
