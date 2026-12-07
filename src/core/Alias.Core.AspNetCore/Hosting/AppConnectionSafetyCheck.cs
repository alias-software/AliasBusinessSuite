using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Alias.Core.AspNetCore.Hosting;

/// <summary>
/// Runs <see cref="AppConnectionSafety"/> in <see cref="IHostedLifecycleService.StartingAsync"/>, i.e. before any hosted
/// service starts (the Data Protection key ring, the web server), so an unsafe connection never serves a request and never
/// touches the key ring. A violation makes the host start throw; the process exits non-zero (see the host's Program).
/// </summary>
internal sealed partial class AppConnectionSafetyCheck : IHostedLifecycleService
{
    private readonly AliasDatabaseConnection _connection;

    private readonly ILogger<AppConnectionSafetyCheck> _logger;

    public AppConnectionSafetyCheck(AliasDatabaseConnection connection, ILogger<AppConnectionSafetyCheck> logger)
    {
        _connection = connection;
        _logger = logger;
    }

    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_connection.ConnectionString))
        {
            throw AppConnectionSafety.Refusal(
                [$"ConnectionStrings:{AliasDatabaseConnection.Name} is not configured (set it through the environment or user-secrets)"]);
        }

        AppConnectionSnapshot snapshot;
        try
        {
            snapshot = await AppConnectionSafety.ReadSnapshotAsync(_connection.ConnectionString, cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException)
        {
            // Connection-string parsing: the framework message may quote a keyword or value of the string, so it is not
            // repeated (L-02 / S-03).
            throw AppConnectionSafety.Refusal(["the connection string is malformed"]);
        }
        catch (NpgsqlException ex)
        {
            // Npgsql messages name the user and host, never the password; the connection string itself is not repeated.
            throw new InvalidOperationException(
                $"ALIAS host refuses to start: the runtime database connection (ConnectionStrings:{AliasDatabaseConnection.Name}) "
                + $"could not be checked: {ex.Message}",
                ex);
        }

        var violations = AppConnectionSafety.Violations(snapshot);
        if (violations.Count > 0)
        {
            throw AppConnectionSafety.Refusal(violations);
        }

        LogChecked(_logger, snapshot.CurrentUser);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Runtime database connection checked: role {Role}, session guards in place.")]
    private static partial void LogChecked(ILogger logger, string role);
}
