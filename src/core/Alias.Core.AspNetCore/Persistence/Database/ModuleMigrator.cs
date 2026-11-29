using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alias.Core.AspNetCore.Persistence.Database;

/// <summary>One module's migrations (own DbContext and history table, ADR-0002).</summary>
/// <param name="Name">Module name for reports, e.g. <c>core</c>.</param>
/// <param name="CreateContext">Creates the module context for a connection string.</param>
public sealed record MigrationModule(string Name, Func<string, DbContext> CreateContext);

/// <summary>Migrations applied to one module by <see cref="ModuleMigrator"/>.</summary>
public sealed record ModuleMigrationResult(string Module, IReadOnlyList<string> Applied);

/// <summary>
/// The product's migration bundle runner: applies module migrations in the declared order (Core, then Connect, then
/// the product), connected as <see cref="DatabaseRoles.Migrator"/>. Refuses any other database user so objects are
/// never owned by an administrator or the runtime role.
/// </summary>
public static class ModuleMigrator
{
    public static async Task<IReadOnlyList<ModuleMigrationResult>> MigrateAsync(
        string migratorConnectionString,
        IReadOnlyList<MigrationModule> modules,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(modules);
        await EnsureConnectedAsMigratorAsync(migratorConnectionString, cancellationToken).ConfigureAwait(false);

        var results = new List<ModuleMigrationResult>(modules.Count);
        foreach (var module in modules)
        {
            var context = module.CreateContext(migratorConnectionString);
            await using (context.ConfigureAwait(false))
            {
                var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
                await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
                results.Add(new ModuleMigrationResult(module.Name, pending));
            }
        }

        return results;
    }

    private static async Task EnsureConnectedAsMigratorAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("SELECT current_user", connection);
        var user = (string?)await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(user, DatabaseRoles.Migrator, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Migrations must run as '{DatabaseRoles.Migrator}' (connected as '{user}'). Provision the roles first.");
        }
    }
}
