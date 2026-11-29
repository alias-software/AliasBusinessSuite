using Alias.Core.AspNetCore.Persistence.Database;

namespace Alias.Crm.Host.Database;

/// <summary>
/// Deploy-time database commands of the CRM host (the product's migration bundle):
/// <list type="bullet">
/// <item><c>db provision-roles</c> — admin connection <c>ConnectionStrings:AliasAdmin</c>; role passwords
/// <c>AliasDatabase:MigratorPassword</c>, <c>AliasDatabase:AppPassword</c>, <c>AliasDatabase:AuditReaderPassword</c>.</item>
/// <item><c>db migrate</c> — <c>ConnectionStrings:AliasMigrator</c>; applies Core, Connect, CRM migrations in order.</item>
/// </list>
/// Values come from environment variables (e.g. <c>ConnectionStrings__AliasMigrator</c>) or user-secrets, never from
/// files in the repository. Connection strings and passwords are never printed.
/// </summary>
public static class DatabaseCommands
{
    public static bool IsDatabaseCommand(string[] args) => args is ["db", ..];

    public static async Task<int> RunAsync(string[] args, IConfiguration configuration, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(output);

        switch (args)
        {
            case ["db", "provision-roles"]:
                {
                    var admin = Required(configuration, "ConnectionStrings:AliasAdmin");
                    var passwords = new DatabaseRolePasswords(
                        Required(configuration, "AliasDatabase:MigratorPassword"),
                        Required(configuration, "AliasDatabase:AppPassword"),
                        Required(configuration, "AliasDatabase:AuditReaderPassword"));
                    await DatabaseRoleProvisioner.ProvisionAsync(admin, passwords, cancellationToken).ConfigureAwait(false);
                    await output.WriteLineAsync($"Provisioned roles {DatabaseRoles.Migrator}, {DatabaseRoles.App}, {DatabaseRoles.AuditReader}.")
                        .ConfigureAwait(false);
                    return 0;
                }

            case ["db", "migrate"]:
                {
                    var migrator = Required(configuration, "ConnectionStrings:AliasMigrator");
                    var results = await ModuleMigrator.MigrateAsync(migrator, CrmDatabase.Modules, cancellationToken).ConfigureAwait(false);
                    foreach (var result in results)
                    {
                        var applied = result.Applied.Count == 0 ? "up to date" : string.Join(", ", result.Applied);
                        await output.WriteLineAsync($"{result.Module}: {applied}").ConfigureAwait(false);
                    }

                    return 0;
                }

            default:
                await output.WriteLineAsync("Usage: Alias.Crm.Host db provision-roles | db migrate").ConfigureAwait(false);
                return 2;
        }
    }

    private static string Required(IConfiguration configuration, string key) =>
        configuration[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Missing configuration value '{key}' (set it through the environment or user-secrets).");
}
