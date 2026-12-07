using Alias.Core.AspNetCore.Audit;
using Alias.Core.AspNetCore.Hosting;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Alias.Core.AspNetCore;

/// <summary>
/// Shared web security of every ALIAS product host (ADR-0002, ADR-0004, ADR-0005, ADR-0006, ADR-0008): runtime database
/// connection with startup safety checks, Identity on the Core tables, cookie session with per-request revalidation,
/// persistent Data Protection keys, company context, permission policies with a deny-by-default fallback, antiforgery,
/// login rate limits, problem details and the minimal audit writer.
/// </summary>
public static class AliasWebHostExtensions
{
    /// <param name="services">Host services.</param>
    /// <param name="applicationName">Fixed Data Protection application name (e.g. <c>alias-crm</c>), never derived from paths.</param>
    /// <param name="permissions">Every permission the product's endpoints may require (one policy each).</param>
    public static IServiceCollection AddAliasWebSecurity(this IServiceCollection services, string applicationName, IEnumerable<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationName);
        ArgumentNullException.ThrowIfNull(permissions);
        var permissionList = permissions.ToList();

        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddProblemDetails();

        // Runtime connection (alias_app) and the startup safety assertions (AT-M1-18), before any other hosted service.
        services.AddSingleton(sp => new AliasDatabaseConnection(
            sp.GetRequiredService<IConfiguration>().GetConnectionString(AliasDatabaseConnection.Name)));
        services.AddHostedService<AppConnectionSafetyCheck>();
        services.AddDbContext<CoreDbContext>((sp, options) =>
            CoreDbContext.ConfigureNpgsql(options, sp.GetRequiredService<AliasDatabaseConnection>().ConnectionString));

        // Identity on core.users (no Identity roles: ALIAS roles are core.roles per membership). Stores.SchemaVersion is
        // deliberately left at its default (T02 handover: design time, tests and runtime build the same model).
        services.AddIdentityCore<AliasUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<CoreDbContext>()
            .AddSignInManager();

        // Key ring only in core.data_protection_keys (encryption at rest is pre-production gate PP-03).
        services.AddDataProtection()
            .SetApplicationName(applicationName)
            .PersistKeysToDbContext<CoreDbContext>();

        services.AddAuthentication(AliasSession.Scheme)
            .AddCookie(AliasSession.Scheme, options =>
            {
                options.Cookie.Name = AliasSession.CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Path = "/";
                options.Cookie.IsEssential = true;
                options.ExpireTimeSpan = AliasSession.IdleTimeout;
                options.SlidingExpiration = true;
                options.Events = new CookieAuthenticationEvents
                {
                    OnValidatePrincipal = SessionValidator.ValidateAsync,
                    OnRedirectToLogin = static context => Problems.WriteAsync(context.HttpContext, Problems.Unauthenticated()),
                    OnRedirectToAccessDenied = static context => Problems.WriteAsync(context.HttpContext, Problems.Forbidden()),
                    OnRedirectToLogout = static _ => Task.CompletedTask,
                    OnRedirectToReturnUrl = static _ => Task.CompletedTask,
                };
            });

        // Session expiry uses the host clock from DI (tests replace it).
        services.AddOptions<CookieAuthenticationOptions>(AliasSession.Scheme)
            .PostConfigure<TimeProvider>(static (options, time) => options.TimeProvider = time);

        services.AddAntiforgery(options =>
        {
            options.HeaderName = AliasSession.AntiforgeryHeaderName;
            options.Cookie.Name = AliasSession.AntiforgeryCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
        });

        services.AddScoped<CompanyContext>();
        services.AddScoped<ICompanyContext>(static sp => sp.GetRequiredService<CompanyContext>());
        services.AddScoped<IAuditWriter, CoreAuditWriter>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResultHandler>();
        services.AddAuthorization(options => PermissionPolicies.Configure(options, permissionList));

        services.AddRateLimiter(LoginRateLimiting.Configure);
        services.AddSingleton<LoginAccountRateLimiter>();
        services.AddSingleton<LoginTimingEqualizer>();
        return services;
    }

    /// <summary>
    /// The security pipeline, in order: problem details for errors → rate limits → authentication (session revalidation)
    /// → company context → authorization (401/403 problems) → antiforgery on state-changing requests. Call before mapping
    /// endpoints.
    /// </summary>
    public static WebApplication UseAliasWebSecurity(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseMiddleware<CompanyContextMiddleware>();
        app.UseAuthorization();
        app.UseMiddleware<AntiforgeryValidationMiddleware>();
        return app;
    }
}
