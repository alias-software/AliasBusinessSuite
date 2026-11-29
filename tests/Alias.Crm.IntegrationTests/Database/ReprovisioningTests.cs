using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>AT-M1-18 (review F-1): provisioning again after migrations (password rotation) succeeds and changes nothing.</summary>
[Collection(SharedProvisioning.Name)]
public sealed class ReprovisioningTests
{
    private const string PrivilegeSnapshot = """
        SELECT n.nspname || '.' || c.relname || ' ' || r.rolname || ' ' ||
               coalesce(string_agg(x.privilege, ',' ORDER BY x.privilege), '-')
        FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        CROSS JOIN (VALUES ('alias_app'), ('alias_audit_reader')) AS r(rolname)
        LEFT JOIN LATERAL (
            SELECT p.privilege FROM unnest(ARRAY['SELECT', 'INSERT', 'UPDATE', 'DELETE', 'TRUNCATE', 'REFERENCES', 'TRIGGER']) AS p(privilege)
            WHERE has_table_privilege(r.rolname, c.oid, p.privilege)) x ON true
        WHERE n.nspname IN ('core', 'connect', 'crm') AND c.relkind IN ('r', 'v', 'p')
        GROUP BY n.nspname, c.relname, r.rolname
        UNION ALL
        SELECT 'role ' || rolname || ' ' || rolsuper || rolcreaterole || rolcreatedb || rolreplication || rolbypassrls || rolinherit || rolcanlogin
        FROM pg_roles WHERE rolname LIKE 'alias\_%'
        UNION ALL
        SELECT 'database ' || coalesce(datacl::text, '-') FROM pg_database WHERE datname = current_database()
        ORDER BY 1
        """;

    private readonly PostgresFixture _db;

    public ReprovisioningTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-18 provisioning again after migrate succeeds with roles and grants unchanged")]
    public async Task ProvisioningAgainAfterMigrateSucceedsWithRolesAndGrantsUnchanged()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_reprovision");
        var admin = _db.Admin("alias_test_reprovision");
        await DatabaseRoleProvisioner.ProvisionAsync(admin, _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator("alias_test_reprovision"), CrmDatabase.Modules, cancellationToken);

        // The migrated schema has TOAST tables owned by alias_migrator in pg_toast; they must not trip the ownership check.
        Assert.True(await Sql.ScalarAsync<long>(
            admin,
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'pg_toast' AND c.relowner = 'alias_migrator'::regrole") > 0);
        var before = await Sql.ColumnAsync(admin, PrivilegeSnapshot);

        await DatabaseRoleProvisioner.ProvisionAsync(admin, _db.Passwords, cancellationToken);

        Assert.Equal(before, await Sql.ColumnAsync(admin, PrivilegeSnapshot));
        Assert.Equal("alias_app", await Sql.ScalarAsync<string>(_db.App("alias_test_reprovision"), "SELECT current_user::text"));
    }
}
