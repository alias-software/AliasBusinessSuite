using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// A separate database of the shared container, provisioned and migrated once per test run, for T03 tests that change
/// database- or role-level state (startup safety, key-ring deletion) and so must not touch <c>alias_test</c>. Only used
/// from the non-parallel <see cref="SharedProvisioning"/> collection (provisioning changes the cluster-global roles).
/// </summary>
internal static class DedicatedDatabase
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly HashSet<string> Ready = new(StringComparer.Ordinal);

    /// <summary>Database for the host-startup safety tests.</summary>
    public const string Startup = "alias_test_t03_startup";

    /// <summary>Database for the key-ring persistence test (its keys are deleted).</summary>
    public const string KeyRing = "alias_test_t03_keyring";

    public static async Task EnsureAsync(PostgresFixture db, string name)
    {
        ArgumentNullException.ThrowIfNull(db);
        var cancellationToken = TestContext.Current.CancellationToken;
        await Gate.WaitAsync(cancellationToken);
        try
        {
            if (Ready.Contains(name))
            {
                return;
            }

            switch (name)
            {
                case Startup:
                    await Sql.ExecAsync(db.Admin(), "CREATE DATABASE alias_test_t03_startup");
                    break;
                case KeyRing:
                    await Sql.ExecAsync(db.Admin(), "CREATE DATABASE alias_test_t03_keyring");
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown dedicated database.");
            }

            await DatabaseRoleProvisioner.ProvisionAsync(db.Admin(name), db.Passwords, cancellationToken);
            await ModuleMigrator.MigrateAsync(db.Migrator(name), CrmDatabase.Modules, cancellationToken);
            Ready.Add(name);
        }
        finally
        {
            Gate.Release();
        }
    }
}
