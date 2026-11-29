using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// AT-M1-18 (provisioning): pre-existing roles are reset or refused. Runs in its <b>own</b> container because it
/// deliberately corrupts the global ALIAS roles, which would disturb the shared fixture.
/// </summary>
public sealed class RoleProvisioningTests : IAsyncLifetime
{
    private PostgreSqlContainer? _container;

    private readonly DatabaseRolePasswords _passwords = new(PostgresFixture.NewPassword(), PostgresFixture.NewPassword(), PostgresFixture.NewPassword());

    private string Admin => new NpgsqlConnectionStringBuilder(_container!.GetConnectionString()) { Pooling = false }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        _container = new PostgreSqlBuilder(PostgresFixture.Image)
            .WithDatabase("alias_test_provisioning")
            .WithUsername("test_admin")
            .WithPassword(PostgresFixture.NewPassword())
            .Build();
        await _container.StartAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }

    [Fact(DisplayName = "AT-M1-18 provisioning resets elevated attributes of pre existing roles")]
    public async Task ProvisioningResetsElevatedAttributesOfPreExistingRoles()
    {
        await Sql.ExecAsync(Admin, "CREATE ROLE alias_app LOGIN SUPERUSER BYPASSRLS CREATEDB CREATEROLE REPLICATION INHERIT");
        await Sql.ExecAsync(Admin, "CREATE ROLE alias_audit_reader LOGIN BYPASSRLS");

        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);

        Assert.Empty(await Sql.ColumnAsync(
            Admin,
            """
            SELECT rolname::text FROM pg_roles
            WHERE rolname IN ('alias_migrator', 'alias_app', 'alias_audit_reader')
              AND (rolsuper OR rolbypassrls OR rolcreatedb OR rolcreaterole OR rolreplication OR rolinherit OR NOT rolcanlogin)
            """));
        Assert.Equal(3L, await Sql.ScalarAsync<long>(Admin, "SELECT count(*) FROM pg_roles WHERE rolname LIKE 'alias\\_%'"));

        // Idempotent: a second run succeeds and changes nothing harmful.
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
    }

    [Theory(DisplayName = "AT-M1-18 provisioning fails when an alias role has memberships in either direction")]
    [InlineData("GRANT alias_app TO alias_test_member")]
    [InlineData("GRANT alias_test_member TO alias_app")]
    public async Task ProvisioningFailsWhenAnAliasRoleHasMembershipsInEitherDirection(string grant)
    {
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
        await Sql.ExecAsync(Admin, "CREATE ROLE alias_test_member NOLOGIN");
        await Sql.ExecAsync(Admin, grant);

        try
        {
            var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
            Assert.Equal("AL010", exception.SqlState);
        }
        finally
        {
            await Sql.ExecAsync(Admin, "DROP ROLE alias_test_member");
        }

        // Membership removed (dropped with the probe role): provisioning succeeds again.
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
    }

    [Theory(DisplayName = "AT-M1-18 provisioning fails when the runtime role owns objects")]
    [InlineData("CREATE TABLE public.alias_test_owned (id int); ALTER TABLE public.alias_test_owned OWNER TO alias_app")]
    [InlineData("CREATE TYPE public.alias_test_type AS (x int); ALTER TYPE public.alias_test_type OWNER TO alias_app")]
    [InlineData("SELECT lo_create(4242); ALTER LARGE OBJECT 4242 OWNER TO alias_app")]
    [InlineData("CREATE SCHEMA alias_test_schema AUTHORIZATION alias_audit_reader")]
    public async Task ProvisioningFailsWhenTheRuntimeRoleOwnsObjects(string setup)
    {
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
        await Sql.ExecAsync(Admin, setup);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
        Assert.Equal("AL011", exception.SqlState);
    }

    [Fact(DisplayName = "AT-M1-18 provisioning fails when the migrator owns objects outside the module schemas")]
    public async Task ProvisioningFailsWhenTheMigratorOwnsObjectsOutsideTheModuleSchemas()
    {
        await ProvisionAndMigrateAsync();
        await Sql.ExecAsync(Admin, "CREATE TYPE public.alias_test_mtype AS (x int); ALTER TYPE public.alias_test_mtype OWNER TO alias_migrator");

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
        Assert.Equal("AL011", exception.SqlState);
    }

    [Fact(DisplayName = "AT-M1-18 provisioning resets role settings so session_replication_role cannot disable triggers")]
    public async Task ProvisioningResetsRoleSettingsSoSessionReplicationRoleCannotDisableTriggers()
    {
        await ProvisionAndMigrateAsync();
        await Sql.ExecAsync(Admin, "ALTER ROLE alias_app SET session_replication_role = replica");
        await Sql.ExecAsync(Admin, "ALTER ROLE alias_app IN DATABASE alias_test_provisioning SET search_path = public");

        // The threat: with the setting, ordinary triggers are skipped for alias_app.
        Assert.Equal("replica", await Sql.ScalarAsync<string>(As("alias_app", _passwords.App), "SHOW session_replication_role"));

        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);

        var app = As("alias_app", _passwords.App);
        Assert.Equal("origin", await Sql.ScalarAsync<string>(app, "SHOW session_replication_role"));
        Assert.Equal(0L, await Sql.ScalarAsync<long>(
            Admin, "SELECT count(*) FROM pg_db_role_setting WHERE setrole = 'alias_app'::regrole"));
        var companyA = await TestData.CompanyAsync(app);
        var companyB = await TestData.CompanyAsync(app);
        var account = await TestData.AccountAsync(app, companyA);
        await Sql.FailsWithAsync(Sql.CompanyIdImmutable, () => Sql.ExecAsync(
            app, "UPDATE crm.accounts SET company_id = @b WHERE id = @id", ("b", companyB), ("id", account)));
    }

    [Theory(DisplayName = "AT-M1-18 provisioning fails closed on dangerous database-wide settings")]
    [InlineData("ALTER DATABASE alias_test_provisioning SET session_replication_role = replica")]
    [InlineData("ALTER DATABASE alias_test_provisioning SET search_path = public")]
    [InlineData("ALTER DATABASE alias_test_provisioning SET app.company_id = '00000000-0000-0000-0000-000000000000'")]
    [InlineData("ALTER DATABASE alias_test_provisioning SET row_security = off")]
    [InlineData("ALTER DATABASE alias_test_provisioning SET alias.provision.app = 'x'")]
    [InlineData("ALTER DATABASE alias_test_provisioning SET \"App.Company_Id\" = '00000000-0000-0000-0000-000000000000'")]
    [InlineData("ALTER ROLE ALL SET session_replication_role = replica")]
    [InlineData("ALTER ROLE ALL SET search_path = public")]
    [InlineData("ALTER ROLE ALL IN DATABASE alias_test_provisioning SET \"Alias.Company\" = 'x'")]
    public async Task ProvisioningFailsClosedOnDangerousDatabaseWideSettings(string setting)
    {
        await Sql.ExecAsync(Admin, setting);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
        Assert.Equal("AL012", exception.SqlState);
    }

    [Theory(DisplayName = "AT-M1-18 provisioning fails closed when the server default of session_replication_role is not origin")]
    [InlineData(true)] // reloaded: visible as reset_val and in pg_file_settings
    [InlineData(false)] // not yet reloaded: only pg_file_settings shows it (review round 3, R3-02)
    public async Task ProvisioningFailsClosedWhenServerDefaultSessionReplicationRoleIsNotOrigin(bool reload)
    {
        await Sql.ExecAsync(Admin, "ALTER SYSTEM SET session_replication_role = replica");
        if (reload)
        {
            await Sql.ScalarAsync<bool>(Admin, "SELECT pg_reload_conf()");

            // The reload is asynchronous: wait until new sessions see the server-level value.
            for (var attempt = 0; attempt < 50 && await Sql.ScalarAsync<string>(Admin, "SHOW session_replication_role") != "replica"; attempt++)
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
        }
        else
        {
            Assert.Equal("origin", await Sql.ScalarAsync<string>(Admin, "SELECT reset_val FROM pg_settings WHERE name = 'session_replication_role'"));
        }

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
        Assert.Equal("AL012", exception.SqlState);
    }

    [Theory(DisplayName = "AT-M1-18 provisioning fails closed on privileges held by an alias role outside the expected set")]
    [InlineData("GRANT SET ON PARAMETER session_replication_role TO alias_app")]
    [InlineData("GRANT ALTER SYSTEM ON PARAMETER work_mem TO alias_audit_reader")]
    [InlineData("GRANT SET ON PARAMETER session_replication_role TO PUBLIC")]
    [InlineData("ALTER DEFAULT PRIVILEGES FOR ROLE alias_migrator GRANT SELECT ON TABLES TO alias_app")]
    [InlineData("CREATE ROLE alias_test_grantee NOLOGIN; ALTER DEFAULT PRIVILEGES FOR ROLE alias_migrator IN SCHEMA core GRANT SELECT ON TABLES TO alias_test_grantee")]
    [InlineData("ALTER DEFAULT PRIVILEGES FOR ROLE alias_migrator GRANT EXECUTE ON FUNCTIONS TO PUBLIC")]
    [InlineData("ALTER DEFAULT PRIVILEGES FOR ROLE test_admin GRANT SELECT ON TABLES TO alias_app")]
    [InlineData("GRANT EXECUTE ON FUNCTION pg_catalog.pg_read_file(text) TO alias_app")]
    [InlineData("CREATE TABLE public.alias_test_granted (id int); GRANT SELECT ON public.alias_test_granted TO alias_audit_reader")]
    [InlineData("GRANT TEMPORARY ON DATABASE alias_test_provisioning TO alias_app")]
    [InlineData("GRANT CONNECT ON DATABASE alias_test_provisioning TO alias_app WITH GRANT OPTION")]
    [InlineData(
        "CREATE FUNCTION core.alias_test_evt() RETURNS event_trigger LANGUAGE plpgsql AS $f$ BEGIN END $f$; " +
        "ALTER FUNCTION core.alias_test_evt() OWNER TO alias_migrator; " +
        "CREATE EVENT TRIGGER alias_test_evt ON ddl_command_start EXECUTE FUNCTION core.alias_test_evt()")]
    public async Task ProvisioningFailsClosedOnPrivilegesHeldOutsideTheExpectedSet(string grant)
    {
        // After migrations the migrator has its expected S-05 default-privilege row and the runtime roles their module
        // grants: provisioning accepts exactly that state.
        await ProvisionAndMigrateAsync();
        Assert.Equal(
            ["alias_migrator 0 f {alias_migrator=X/alias_migrator}"],
            await Sql.ColumnAsync(Admin, "SELECT defaclrole::regrole::text || ' ' || defaclnamespace || ' ' || defaclobjtype::text || ' ' || defaclacl::text FROM pg_default_acl"));
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
        await Sql.ExecAsync(Admin, grant);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
        Assert.Equal("AL013", exception.SqlState);
    }

    [Theory(DisplayName = "AT-M1-18 provisioning never runs migrator controlled code on the superuser connection")]
    // Review round 3 SEC R3-01: the history table replaced by a view whose function would run as the invoking superuser.
    [InlineData(
        "DROP TABLE core.__ef_migrations_core; " +
        "CREATE VIEW core.__ef_migrations_core AS SELECT core.alias_test_probe() AS migration_id, '10.0.15'::text AS product_version",
        null)]
    // Sweep finding: a schema named after the admin user ("$user" in the default search_path) with a better-matching
    // format(text, text) than pg_catalog.format(text, VARIADIC "any"). Provisioning then fails on the schema the
    // migrator owns (AL011).
    [InlineData(
        "CREATE SCHEMA test_admin; " +
        "CREATE FUNCTION test_admin.format(a text, b text) RETURNS text LANGUAGE plpgsql AS $f$ " +
        "BEGIN PERFORM core.alias_test_probe(); RETURN pg_catalog.format(a, b); END $f$",
        "AL011")]
    public async Task ProvisioningNeverRunsMigratorControlledCodeOnTheSuperuserConnection(string trap, string? expectedSqlState)
    {
        await ProvisionAndMigrateAsync();
        var migrator = As("alias_migrator", _passwords.Migrator);

        // The probe counts its calls in a sequence (nextval survives a rollback) and tries to make the migrator superuser.
        await Sql.ExecAsync(
            migrator,
            "CREATE SEQUENCE core.alias_test_probe_calls; " +
            "CREATE FUNCTION core.alias_test_probe() RETURNS text LANGUAGE plpgsql AS $f$ " +
            "BEGIN PERFORM nextval('core.alias_test_probe_calls'); " +
            "BEGIN EXECUTE 'ALTER ROLE alias_migrator SUPERUSER'; EXCEPTION WHEN OTHERS THEN NULL; END; " +
            "RETURN '20261128170233_RevokeDefaultFunctionExecute'; END $f$");
        await Sql.ExecAsync(migrator, trap);

        if (expectedSqlState is null)
        {
            await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
        }
        else
        {
            await Sql.FailsWithAsync(expectedSqlState, () =>
                DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
        }

        Assert.False(await Sql.ScalarAsync<bool>(migrator, "SELECT is_called FROM core.alias_test_probe_calls"));
        Assert.False(await Sql.ScalarAsync<bool>(Admin, "SELECT rolsuper FROM pg_roles WHERE rolname = 'alias_migrator'"));
    }

    [Fact(DisplayName = "AT-M1-18 provisioning permits but does not require default privileges added by a later migration")]
    public async Task ProvisioningPermitsButDoesNotRequireDefaultPrivilegesAddedByALaterMigration()
    {
        // Review round 4 R4-1: a row in the allowed set (simulating a newer migration) passes whether present or not;
        // the same row outside the allowed set fails.
        string[] allowed = ["core r {alias_test_grantee=r/alias_migrator}"];
        await ProvisionAndMigrateAsync();
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, allowed, TestContext.Current.CancellationToken);

        await Sql.ExecAsync(Admin, "CREATE ROLE alias_test_grantee NOLOGIN; ALTER DEFAULT PRIVILEGES FOR ROLE alias_migrator IN SCHEMA core GRANT SELECT ON TABLES TO alias_test_grantee");
        Assert.Contains(
            allowed[0],
            await Sql.ColumnAsync(Admin, "SELECT coalesce(n.nspname::text, '-') || ' ' || d.defaclobjtype::text || ' ' || d.defaclacl::text FROM pg_default_acl d LEFT JOIN pg_namespace n ON n.oid = d.defaclnamespace"));

        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, allowed, TestContext.Current.CancellationToken);
        await Sql.FailsWithAsync("AL013", () => DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "AT-M1-18 no event trigger runs on the provisioning session on PostgreSQL 17 and later")]
    public async Task NoEventTriggerRunsOnTheProvisioningSession()
    {
        // Review round 4 R4-01: superuser-owned (so not refused by AL013) login and ddl_command_start triggers that count
        // calls from sessions with the provisioner's pinned search_path.
        await Sql.ExecAsync(
            Admin,
            "CREATE SEQUENCE public.alias_test_evt_calls; " +
            "CREATE FUNCTION public.alias_test_evt() RETURNS event_trigger LANGUAGE plpgsql AS $f$ BEGIN " +
            "IF current_setting('search_path') LIKE 'pg_catalog%' THEN PERFORM nextval('public.alias_test_evt_calls'); END IF; END $f$; " +
            "CREATE EVENT TRIGGER alias_test_evt_login ON login EXECUTE FUNCTION public.alias_test_evt(); " +
            "CREATE EVENT TRIGGER alias_test_evt_ddl ON ddl_command_start EXECUTE FUNCTION public.alias_test_evt()");
        const string Calls = "SELECT CASE WHEN is_called THEN last_value ELSE 0 END FROM public.alias_test_evt_calls";

        // Control: the same session settings without event_triggers=off fire both triggers.
        var pinnedOnly = new NpgsqlConnectionStringBuilder(Admin) { SearchPath = "pg_catalog, pg_temp" }.ConnectionString;
        await Sql.ExecAsync(pinnedOnly, "REVOKE CREATE ON SCHEMA public FROM PUBLIC");
        var before = await Sql.ScalarAsync<long>(Admin, Calls);
        Assert.Equal(2L, before);

        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);

        Assert.Equal(before, await Sql.ScalarAsync<long>(Admin, Calls));
    }

    private async Task ProvisionAndMigrateAsync()
    {
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
        await ModuleMigrator.MigrateAsync(As("alias_migrator", _passwords.Migrator), CrmDatabase.Modules, TestContext.Current.CancellationToken);
    }

    private string As(string role, string password) =>
        new NpgsqlConnectionStringBuilder(_container!.GetConnectionString())
        {
            Username = role,
            Password = password,
            Pooling = false,
        }.ConnectionString;
}
