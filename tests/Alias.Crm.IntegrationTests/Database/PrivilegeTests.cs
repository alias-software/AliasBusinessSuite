namespace Alias.Crm.IntegrationTests.Database;

/// <summary>AT-M1-18 (database part): privilege separation and append-only audit (ADR-0006).</summary>
public sealed class PrivilegeTests
{
    private readonly PostgresFixture _db;

    public PrivilegeTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-18 app role can insert audit but cannot update delete or truncate")]
    public async Task AppRoleCanInsertAuditButCannotUpdateDeleteOrTruncate()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var id = await TestData.AuditEventAsync(_db.App(), company);

        await Sql.FailsWithAsync(Sql.InsufficientPrivilege, () =>
            Sql.ExecAsync(_db.App(), "UPDATE core.audit_events SET outcome = 'failed' WHERE id = @id", ("id", id)));
        await Sql.FailsWithAsync(Sql.InsufficientPrivilege, () =>
            Sql.ExecAsync(_db.App(), "DELETE FROM core.audit_events WHERE id = @id", ("id", id)));
        await Sql.FailsWithAsync(Sql.InsufficientPrivilege, () => Sql.ExecAsync(_db.App(), "TRUNCATE core.audit_events"));

        Assert.Equal(1L, await Sql.ScalarAsync<long>(_db.AuditReader(), "SELECT count(*) FROM core.audit_events WHERE id = @id", ("id", id)));
    }

    [Fact(DisplayName = "AT-M1-18 audit trigger blocks update delete truncate even for the owner")]
    public async Task AuditTriggerBlocksUpdateDeleteTruncateEvenForTheOwner()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var id = await TestData.AuditEventAsync(_db.App(), company);

        // alias_migrator owns the table and therefore has every privilege: only the trigger stops it.
        await Sql.FailsWithAsync(Sql.AuditAppendOnly, () =>
            Sql.ExecAsync(_db.Migrator(), "UPDATE core.audit_events SET outcome = 'failed' WHERE id = @id", ("id", id)));
        await Sql.FailsWithAsync(Sql.AuditAppendOnly, () =>
            Sql.ExecAsync(_db.Migrator(), "DELETE FROM core.audit_events WHERE id = @id", ("id", id)));
        await Sql.FailsWithAsync(Sql.AuditAppendOnly, () => Sql.ExecAsync(_db.Migrator(), "TRUNCATE core.audit_events"));

        Assert.Equal("success", await Sql.ScalarAsync<string>(_db.AuditReader(), "SELECT outcome FROM core.audit_events WHERE id = @id", ("id", id)));
    }

    [Fact(DisplayName = "AT-M1-18 app role reads audit only through the company filtered view")]
    public async Task AppRoleReadsAuditOnlyThroughTheCompanyFilteredView()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var eventA = await TestData.AuditEventAsync(_db.App(), companyA);
        await TestData.AuditEventAsync(_db.App(), companyB);
        var tenantEvent = await TestData.AuditEventAsync(_db.App(), null);

        await Sql.FailsWithAsync(Sql.InsufficientPrivilege, () =>
            Sql.ScalarAsync<long>(_db.App(), "SELECT count(*) FROM core.audit_events"));

        // No company setting: the view returns nothing.
        Assert.Equal(0L, await Sql.ScalarAsync<long>(_db.App(), "SELECT count(*) FROM core.company_audit_events"));

        // Company A selected: only A's events.
        var visible = await Sql.ColumnAsync(
            _db.App(),
            "SELECT set_config('app.company_id', @company, false); SELECT id::text FROM core.company_audit_events",
            ("company", companyA.ToString()));
        Assert.Equal([eventA.ToString()], visible);

        // Tenant-level events only with the explicit TenantAdmin flag.
        var withTenant = await Sql.ColumnAsync(
            _db.App(),
            """
            SELECT set_config('app.company_id', @company, false), set_config('app.audit_tenant_events', 'on', false);
            SELECT id::text FROM core.company_audit_events WHERE id = ANY(@ids) ORDER BY id::text
            """,
            ("company", companyA.ToString()),
            ("ids", new[] { eventA, tenantEvent }));
        Assert.Equal(new[] { eventA.ToString(), tenantEvent.ToString() }.Order(StringComparer.Ordinal), withTenant);
    }

    [Fact(DisplayName = "AT-M1-18 audit reader can only read audit")]
    public async Task AuditReaderCanOnlyReadAudit()
    {
        var company = await TestData.CompanyAsync(_db.App());
        await TestData.AuditEventAsync(_db.App(), company);

        Assert.True(await Sql.ScalarAsync<long>(_db.AuditReader(), "SELECT count(*) FROM core.audit_events") >= 1);
        await Sql.FailsWithAsync(Sql.InsufficientPrivilege, () => TestData.AuditEventAsync(_db.AuditReader(), company));
        await Sql.FailsWithAsync(Sql.InsufficientPrivilege, () =>
            Sql.ScalarAsync<long>(_db.AuditReader(), "SELECT count(*) FROM crm.accounts"));
        await Sql.FailsWithAsync(Sql.InsufficientPrivilege, () =>
            Sql.ScalarAsync<long>(_db.AuditReader(), "SELECT count(*) FROM core.users"));
    }

    [Theory(DisplayName = "AT-M1-18 app role cannot run ddl")]
    [InlineData("CREATE TABLE crm.app_probe (id int)")]
    [InlineData("CREATE TABLE public.app_probe (id int)")]
    [InlineData("CREATE SCHEMA app_probe")]
    [InlineData("CREATE TEMP TABLE app_probe (id int)")]
    [InlineData("ALTER TABLE crm.accounts ADD COLUMN probe int")]
    [InlineData("DROP TABLE crm.accounts")]
    [InlineData("TRUNCATE crm.accounts")]
    [InlineData("CREATE INDEX ix_probe ON crm.accounts (city)")]
    [InlineData("ALTER TABLE core.audit_events DISABLE TRIGGER trg_audit_events_append_only")]
    [InlineData("DROP TRIGGER trg_accounts_company_id_immutable ON crm.accounts")]
    [InlineData("CREATE FUNCTION crm.app_probe() RETURNS int LANGUAGE sql AS 'SELECT 1'")]
    [InlineData("ALTER TABLE core.audit_events OWNER TO alias_app")]
    [InlineData("ALTER ROLE alias_app BYPASSRLS")]
    public async Task AppRoleCannotRunDdl(string statement)
    {
        await Sql.FailsWithAsync(Sql.InsufficientPrivilege, () => Sql.ExecAsync(_db.App(), statement));
    }

    [Fact(DisplayName = "AT-M1-18 roles have no elevated attributes memberships or ownership")]
    public async Task RolesHaveNoElevatedAttributesMembershipsOrOwnership()
    {
        var elevated = await Sql.ColumnAsync(
            _db.Admin(),
            """
            SELECT rolname::text FROM pg_roles
            WHERE rolname IN ('alias_migrator', 'alias_app', 'alias_audit_reader')
              AND (rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication OR rolbypassrls OR rolinherit OR NOT rolcanlogin)
            """);
        Assert.Empty(elevated);

        Assert.Equal(0L, await Sql.ScalarAsync<long>(
            _db.Admin(),
            """
            SELECT count(*) FROM pg_auth_members m
            WHERE m.member IN (SELECT oid FROM pg_roles WHERE rolname LIKE 'alias\_%')
               OR m.roleid IN (SELECT oid FROM pg_roles WHERE rolname LIKE 'alias\_%')
            """));

        // Every module table, view and sequence is owned by the migrator; the runtime and reader roles own nothing.
        Assert.Empty(await Sql.ColumnAsync(
            _db.Admin(),
            """
            SELECT n.nspname || '.' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname IN ('core', 'connect', 'crm') AND c.relowner <> 'alias_migrator'::regrole
            """));
        Assert.Equal(0L, await Sql.ScalarAsync<long>(
            _db.Admin(),
            "SELECT count(*) FROM pg_class WHERE relowner IN ('alias_app'::regrole, 'alias_audit_reader'::regrole)"));
    }

    [Fact(DisplayName = "AT-M1-18 table grants match ADR-0006")]
    public async Task TableGrantsMatchAdr0006()
    {
        // Actual privileges of alias_app / alias_audit_reader on every relation of the module schemas.
        var actual = await Sql.ColumnAsync(
            _db.Admin(),
            """
            SELECT n.nspname || '.' || c.relname || ' ' || r.rolname || ' ' ||
                   coalesce(string_agg(p.privilege, ',' ORDER BY p.privilege), '-')
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            CROSS JOIN (VALUES ('alias_app'), ('alias_audit_reader')) AS r(rolname)
            LEFT JOIN LATERAL (
                SELECT x.privilege FROM unnest(ARRAY['SELECT', 'INSERT', 'UPDATE', 'DELETE', 'TRUNCATE', 'REFERENCES', 'TRIGGER']) AS x(privilege)
                WHERE has_table_privilege(r.rolname, c.oid, x.privilege)) p ON true
            WHERE n.nspname IN ('core', 'connect', 'crm') AND c.relkind IN ('r', 'v', 'p')
            GROUP BY n.nspname, c.relname, r.rolname
            ORDER BY 1
            """);

        const string Dml = "DELETE,INSERT,SELECT,UPDATE";
        var expected = new List<string>();
        foreach (var table in new[]
        {
            "connect.connections", "connect.dead_letters", "connect.external_links", "connect.sync_runs", "connect.sync_watermarks",
            "core.companies", "core.idempotency_records", "core.membership_roles", "core.memberships", "core.role_permissions",
            "core.roles", "core.user_claims", "core.user_logins", "core.user_tokens", "core.users", "crm.accounts",
        })
        {
            expected.Add($"{table} alias_app {Dml}");
            expected.Add($"{table} alias_audit_reader -");
        }

        expected.AddRange(
        [
            "connect.__ef_migrations_connect alias_app -", "connect.__ef_migrations_connect alias_audit_reader -",
            "core.__ef_migrations_core alias_app -", "core.__ef_migrations_core alias_audit_reader -",
            "core.audit_events alias_app INSERT", "core.audit_events alias_audit_reader SELECT",
            "core.company_audit_events alias_app SELECT", "core.company_audit_events alias_audit_reader -",
            "core.data_protection_keys alias_app INSERT,SELECT", "core.data_protection_keys alias_audit_reader -",
            "crm.__ef_migrations_crm alias_app -", "crm.__ef_migrations_crm alias_audit_reader -",
        ]);

        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }

    [Fact(DisplayName = "AT-M1-18 provisioned passwords are scram verifiers and work")]
    public async Task ProvisionedPasswordsAreScramVerifiersAndWork()
    {
        var stored = await Sql.ColumnAsync(
            _db.Admin(),
            "SELECT rolpassword FROM pg_authid WHERE rolname IN ('alias_migrator', 'alias_app', 'alias_audit_reader')");

        Assert.Equal(3, stored.Count);
        Assert.All(stored, verifier => Assert.StartsWith("SCRAM-SHA-256$4096:", verifier, StringComparison.Ordinal));
        Assert.Equal("alias_app", await Sql.ScalarAsync<string>(_db.App(), "SELECT current_user::text"));
        Assert.Equal("alias_audit_reader", await Sql.ScalarAsync<string>(_db.AuditReader(), "SELECT current_user::text"));
    }

    [Fact(DisplayName = "AT-M1-18 functions created by the migrator are not executable by PUBLIC")]
    public async Task FunctionsCreatedByTheMigratorAreNotExecutableByPublic()
    {
        // Probe function exists only inside this uncommitted transaction (rolled back when the connection closes).
        var executable = await Sql.ColumnAsync(
            _db.Migrator(),
            "BEGIN; CREATE FUNCTION crm.privilege_probe() RETURNS int LANGUAGE sql AS 'SELECT 1'; " +
            "SELECT has_function_privilege('alias_app', 'crm.privilege_probe()', 'EXECUTE')::text " +
            "|| ' ' || has_function_privilege('alias_app', 'core.reject_company_id_change()', 'EXECUTE')::text " +
            "|| ' ' || has_function_privilege('alias_app', 'core.reject_audit_modification()', 'EXECUTE')::text");

        Assert.Equal(["false false false"], executable);
    }
}
