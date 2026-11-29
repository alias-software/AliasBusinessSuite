using Alias.Crm.Host.Database;

var builder = WebApplication.CreateBuilder(args);

// Deploy-time database commands (migration bundle): `db provision-roles`, `db migrate`. They exit without starting the web host.
if (DatabaseCommands.IsDatabaseCommand(args))
{
    return await DatabaseCommands.RunAsync(args, builder.Configuration, Console.Out, CancellationToken.None).ConfigureAwait(false);
}

builder.Services.AddHealthChecks();

var app = builder.Build();

// Liveness only: reports that the process is up. It runs no registered checks (database and
// dependency checks belong to a separate readiness endpoint). Explicitly anonymous so that the
// deny-by-default fallback authorization policy added later (ADR-0005) does not hide it.
app.MapHealthChecks("/health/live", new() { Predicate = static _ => false })
    .AllowAnonymous();

await app.RunAsync().ConfigureAwait(false);
return 0;
