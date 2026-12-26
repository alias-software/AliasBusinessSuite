using System.Reflection;
using Alias.Connect.Abstractions;
using Alias.Connect.Runtime.Persistence;
using Alias.Core.AspNetCore;
using Alias.Core.AspNetCore.Endpoints;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Web;
using Alias.Core.Identity;
using Alias.Crm;
using Alias.Crm.Accounts;
using Alias.Crm.Host.Composition;
using Alias.Crm.Host.Connect;
using Alias.Crm.Host.Database;
using Alias.Crm.Host.OpenApi;
using Alias.Crm.Persistence;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Deploy-time database commands (migration bundle): `db provision-roles`, `db migrate`. They exit without starting the web host.
if (DatabaseCommands.IsDatabaseCommand(args))
{
    return await DatabaseCommands.RunAsync(args, builder.Configuration, Console.Out, CancellationToken.None).ConfigureAwait(false);
}

builder.Services.AddHealthChecks();

// Runtime connection ConnectionStrings:AliasApp (role alias_app, checked at startup), Identity, cookie session,
// Data Protection keys in core.data_protection_keys, company context, permission policies, antiforgery (ADR-0004/5/6/8).
builder.Services.AddAliasWebSecurity(
    applicationName: "alias-crm",
    permissions: new[]
    {
        CrmPermissions.AccountsRead,
        CrmPermissions.AccountsCreate,
        ConnectPermissions.SyncRun,
        CorePermissions.AuditRead,
        CorePermissions.UsersManage,
    });

// Module contexts on the request's shared connection and unit of work, with the company guard and query filters (T04).
builder.Services.AddAliasDbContext<CrmDbContext>(CrmDbContext.MigrationsHistoryTable, CrmDbContext.Schema);
builder.Services.AddAliasDbContext<ConnectDbContext>(ConnectDbContext.MigrationsHistoryTable, ConnectDbContext.Schema);

// Connect runtime (sync runs, credentials, CRM and audit ports) and the ERP adapters this environment may use (ADR-0014).
builder.Services.AddConnectRuntime();
builder.Services.AddConnectAdapters(builder.Configuration, builder.Environment);

// The built web app (web/apps/crm/dist) on the API's origin, when Alias:WebApp:Path names it.
builder.Services.AddAliasWebApp();

// OpenAPI document generator for the committed contract openapi/crm.v1.json; no endpoint serves it.
builder.Services.AddCrmOpenApiDocument();

await using var app = builder.Build();

app.UseAliasWebSecurity();

// Liveness only: reports that the process is up. It runs no registered checks (database and
// dependency checks belong to a separate readiness endpoint). Explicitly anonymous so that the
// deny-by-default fallback authorization policy (ADR-0005) does not hide it.
app.MapHealthChecks("/health/live", new() { Predicate = static _ => false })
    .AllowAnonymous();

app.MapAliasWebApp();

var api = app.MapGroup("/api/v1");
api.MapAliasAuthEndpoints();
api.MapAliasUserSessionEndpoints();
api.MapAliasAuditEndpoints();
api.MapCrmAccountEndpoints();
api.MapConnectEndpoints();

try
{
    await app.RunAsync().ConfigureAwait(false);
    return 0;
}
catch (Exception ex) when (ex is InvalidOperationException or AggregateException or OptionsValidationException
    && Assembly.GetEntryAssembly() == typeof(Program).Assembly)
{
    // Startup refused (e.g. AT-M1-18 safety assertions) while this host is the process: exit code 1 with the reason on
    // stderr (the host has also logged it). The message names the violated conditions and never contains the connection
    // string or a password. When another process hosts this entry point (WebApplicationFactory, tooling), the exception
    // propagates to that caller instead.
    await Console.Error.WriteLineAsync("ALIAS CRM host did not start: " + ex.Message).ConfigureAwait(false);
    return 1;
}
