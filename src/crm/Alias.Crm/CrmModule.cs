using Alias.Core.AspNetCore.Persistence;
using Alias.Crm.Accounts;
using Alias.Crm.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm;

/// <summary>Registration of the CRM product: a new CRM object adds its service and its endpoints here, not in the host.</summary>
public static class CrmModule
{
    /// <summary>Every permission the CRM endpoints may require.</summary>
    public static IReadOnlyList<string> Permissions { get; } = [CrmPermissions.AccountsRead, CrmPermissions.AccountsCreate];

    /// <summary>The CRM database context, company-scoped on the request's connection, and the application services.</summary>
    public static IServiceCollection AddCrm(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddAliasDbContext<CrmDbContext>(CrmDbContext.MigrationsHistoryTable, CrmDbContext.Schema);
        services.AddScoped<AccountService>();
        return services;
    }

    /// <param name="api">The host's <c>/api/v1</c> group.</param>
    public static IEndpointRouteBuilder MapCrmEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapCrmAccountEndpoints();
        return api;
    }
}
