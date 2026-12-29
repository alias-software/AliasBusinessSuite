using Alias.Core.AspNetCore.Audit;
using Alias.Core.AspNetCore.Hosting;
using Alias.Core.AspNetCore.Idempotency;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.AspNetCore.Web;
using Alias.Core.Audit;
using Alias.Core.Domain;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Alias.Core.AspNetCore;

/// <summary>
/// Shared web security of every ALIAS product host (ADR-0002, ADR-0004, ADR-0005, ADR-0006, ADR-0008): runtime database
/// connection with startup safety checks, Identity on the Core tables, cookie session with per-request revalidation,
/// persistent Data Protection keys, company context, permission policies with a deny-by-default fallback, antiforgery,
/// login rate limits, problem details, the audit service (redaction, client IP, denial flood control), the request unit of
/// work on one shared connection, and the company scope (SaveChanges guard, query filters, 404 on a violation).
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

        // First in the list, before the framework's host filtering: security headers on every response, no server banner, and
        // no HTML page for a refused host name.
        services.Insert(0, ServiceDescriptor.Singleton<IStartupFilter, SecurityHeaders>());
        services.Configure<KestrelServerOptions>(static options => options.AddServerHeader = false);
        services.Configure<HostFilteringOptions>(static options => options.IncludeFailureMessage = false);

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<BusinessCalendarOptions>()
            .BindConfiguration(BusinessCalendarOptions.Section)
            .Validate(static o => o.IsValid(), "Alias:BusinessTimeZone must be a time zone known to this machine, e.g. Africa/Casablanca.")
            .ValidateOnStart();
        services.AddSingleton(static sp => new BusinessCalendar(
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<IOptions<BusinessCalendarOptions>>().Value.Zone()));
        services.AddHttpContextAccessor();
        // Every problem gets a stable type "/problems/<slug>" (review M-02): ours set it explicitly; framework problems
        // (status-code pages, exception handler) get the slug of their status and a generic message key.
        services.AddProblemDetails(options => options.CustomizeProblemDetails = static context =>
        {
            var problem = context.ProblemDetails;
            if (problem.Type is null || !problem.Type.StartsWith(Problems.TypePrefix, StringComparison.Ordinal))
            {
                var slug = Problems.SlugForStatus(problem.Status ?? context.HttpContext.Response.StatusCode);
                problem.Type = Problems.TypePrefix + slug;
                problem.Extensions.TryAdd("messageKey", Problems.FrameworkMessageKey(slug));
            }
        });

        // Runtime connection (alias_app) and the startup safety assertions (AT-M1-18), before any other hosted service.
        services.AddSingleton(sp => new AliasDatabaseConnection(
            sp.GetRequiredService<IConfiguration>().GetConnectionString(AliasDatabaseConnection.Name)));
        services.AddHostedService<AppConnectionSafetyCheck>();

        // One NpgsqlDataSource per host; per DI scope one shared connection and unit of work (T04 item 2). Product hosts
        // register their module contexts the same way (AddAliasDbContext), with the company guard and query filters.
        services.AddAliasDbContext<CoreDbContext>(CoreDbContext.MigrationsHistoryTable, CoreDbContext.Schema);

        // Identity on core.users (no Identity roles: ALIAS roles are core.roles per membership). Stores.SchemaVersion is
        // deliberately left at its default (T02 handover: design time, tests and runtime build the same model).
        services.AddIdentityCore<AliasUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<CoreDbContext>();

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
        services.AddOptions<AuditClientIpOptions>()
            .BindConfiguration(AuditClientIpOptions.Section)
            .Validate(static o => o.IsValid(), "Alias:Audit:ClientIp prefix lengths must be 0-32 (IPv4) and 0-128 (IPv6).")
            .ValidateOnStart();
        services.AddOptions<DenialFloodControlOptions>()
            .BindConfiguration(DenialFloodControlOptions.Section)
            .Validate(static o => o.IsValid(), DenialFloodControlOptions.ValidationMessage)
            .ValidateOnStart();
        services.AddSingleton<DenialFloodControl>();
        services.AddExceptionHandler<CompanyScopeViolationHandler>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResultHandler>();
        services.AddAuthorization(options => PermissionPolicies.Configure(options, permissionList));

        // The host does not start when an endpoint names a policy missing from the list above (N-06).
        services.AddSingleton(new RegisteredPolicies(permissionList));
        services.AddSingleton<IStartupFilter, EndpointPolicyCheck>();

        // Idempotent writes (ADR-0008), opted in per endpoint with WithIdempotentWrite.
        services.AddOptions<IdempotencyOptions>()
            .BindConfiguration(IdempotencyOptions.Section)
            .Validate(static o => o.IsValid(), "Alias:Idempotency:LockTimeout must be between 1 ms and 30 s.")
            .ValidateOnStart();
        services.AddScoped<IdempotencyClaims>();

        services.AddRateLimiter(LoginRateLimiting.Configure);
        services.AddSingleton<LoginAccountRateLimiter>();
        services.AddScoped<LoginTimingEqualizer>();
        return services;
    }

    /// <summary>
    /// The security pipeline, in order: problem details for errors → routing and the web app's files → rate limits
    /// → authentication (session revalidation) → company context → authorization (401/403 problems) → antiforgery on
    /// state-changing requests. Call before mapping endpoints.
    /// </summary>
    public static WebApplication UseAliasWebSecurity(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        // No caching of API responses (review S-04): set when the response starts, so error paths keep it too.
        app.Use(static (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.OnStarting(
                    static state =>
                    {
                        ((HttpResponse)state).Headers.CacheControl = "no-store";
                        return Task.CompletedTask;
                    },
                    context.Response);
            }

            return next(context);
        });
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        // Routing here and not at its default place, first: the static files run inside it, and pages right after it, both
        // before authentication.
        app.UseRouting();
        app.UseWebAppRoutes();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseMiddleware<CompanyContextMiddleware>();
        app.UseAuthorization();

        // Built-in antiforgery middleware placed explicitly (review S-08): it validates only form-bound endpoints (none in
        // T03); without this call WebApplication would insert it at a framework-chosen position.
        app.UseAntiforgery();
        app.UseMiddleware<AntiforgeryValidationMiddleware>();
        return app;
    }
}
