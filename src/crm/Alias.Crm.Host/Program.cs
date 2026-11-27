var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

// Liveness only: reports that the process is up. It runs no registered checks (database and
// dependency checks belong to a separate readiness endpoint). Explicitly anonymous so that the
// deny-by-default fallback authorization policy added later (ADR-0005) does not hide it.
app.MapHealthChecks("/health/live", new() { Predicate = static _ => false })
    .AllowAnonymous();

await app.RunAsync().ConfigureAwait(false);
