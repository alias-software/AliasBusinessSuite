namespace Alias.Crm.IntegrationTests.Database;

/// <summary>AT-M1-16 (database part): composite foreign keys and the company_id immutability trigger (ADR-0004).</summary>
public sealed class CompanyIsolationTests
{
    private const string ConventionViolationsSql = """
        WITH owned AS (
            SELECT c.oid, n.nspname || '.' || c.relname AS name, a.attnum, a.attnotnull
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = 'company_id' AND NOT a.attisdropped
            WHERE n.nspname IN ('core', 'connect', 'crm') AND c.relkind = 'r' AND c.oid <> 'core.audit_events'::regclass
        ), id_col AS (
            SELECT o.oid, a.attnum FROM owned o JOIN pg_attribute a ON a.attrelid = o.oid AND a.attname = 'id'
        )
        SELECT o.name || ': company_id nullable' FROM owned o WHERE NOT o.attnotnull
        UNION ALL
        SELECT o.name || ': no FK company_id -> core.companies(id)' FROM owned o
        WHERE NOT EXISTS (SELECT 1 FROM pg_constraint k WHERE k.conrelid = o.oid AND k.contype = 'f'
                          AND k.confrelid = 'core.companies'::regclass AND k.conkey = ARRAY[o.attnum])
        UNION ALL
        SELECT o.name || ': no unique (company_id, id)' FROM owned o JOIN id_col i ON i.oid = o.oid
        WHERE NOT EXISTS (SELECT 1 FROM pg_constraint k WHERE k.conrelid = o.oid AND k.contype IN ('u', 'p')
                          AND k.conkey = ARRAY[o.attnum, i.attnum])
        UNION ALL
        SELECT o.name || ': no index leading with company_id' FROM owned o
        WHERE NOT EXISTS (SELECT 1 FROM pg_index x WHERE x.indrelid = o.oid AND x.indkey[0] = o.attnum)
        UNION ALL
        SELECT o.name || ': no company_id immutability trigger' FROM owned o
        WHERE NOT EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid = o.oid AND NOT t.tgisinternal AND t.tgenabled = 'O'
                          AND t.tgfoid = 'core.reject_company_id_change()'::regprocedure)
        UNION ALL
        SELECT o.name || ': FK ' || k.conname || ' to company-owned ' || r.name || ' does not pair company_id with company_id'
        FROM owned o
        JOIN pg_constraint k ON k.conrelid = o.oid AND k.contype = 'f'
        JOIN owned r ON r.oid = k.confrelid
        WHERE array_position(k.conkey, o.attnum) IS NULL
           OR array_position(k.conkey, o.attnum) IS DISTINCT FROM array_position(k.confkey, r.attnum)
        UNION ALL
        SELECT 'expected company-owned tables, found ' || count(*) FROM owned HAVING count(*) <> 9
        """;

    private readonly PostgresFixture _db;

    public CompanyIsolationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-16 composite foreign key rejects sync run pointing to another company's connection")]
    public async Task CompositeForeignKeyRejectsSyncRunPointingToAnotherCompanysConnection()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var connectionA = await TestData.ConnectionAsync(_db.App(), companyA);
        const string InsertRun = """
            INSERT INTO connect.sync_runs (id, company_id, connection_id, object_type, status, started_at, finished_at, lease_expires_at,
                records_read, records_created, records_updated, records_skipped, records_failed)
            VALUES (@id, @company, @connection, 'customers', 'succeeded', now(), now(), NULL, 0, 0, 0, 0, 0)
            """;

        var exception = await Sql.FailsWithAsync(Sql.ForeignKeyViolation, () => Sql.ExecAsync(
            _db.App(), InsertRun, ("id", Guid.CreateVersion7()), ("company", companyB), ("connection", connectionA)));
        Assert.Equal("fk_sync_runs_connections_company_id_connection_id", exception.ConstraintName);

        // Same parent in its own company is accepted.
        Assert.Equal(1, await Sql.ExecAsync(_db.App(), InsertRun, ("id", Guid.CreateVersion7()), ("company", companyA), ("connection", connectionA)));
    }

    [Fact(DisplayName = "AT-M1-16 composite foreign key rejects external link and membership role across companies")]
    public async Task CompositeForeignKeyRejectsExternalLinkAndMembershipRoleAcrossCompanies()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var connectionA = await TestData.ConnectionAsync(_db.App(), companyA);
        var user = await TestData.UserAsync(_db.App());
        var membershipA = await TestData.MembershipAsync(_db.App(), companyA, user);
        var role = Guid.CreateVersion7();
        await Sql.ExecAsync(_db.App(), "INSERT INTO core.roles (id, name, created_at) VALUES (@id, @name, now())", ("id", role), ("name", "Probe-" + role));

        await Sql.FailsWithAsync(Sql.ForeignKeyViolation, () => Sql.ExecAsync(
            _db.App(),
            """
            INSERT INTO connect.external_links (id, company_id, connection_id, object_type, external_id, alias_object_id, created_at, updated_at)
            VALUES (@id, @company, @connection, 'customers', 'EXT-1', @object, now(), now())
            """,
            ("id", Guid.CreateVersion7()),
            ("company", companyB),
            ("connection", connectionA),
            ("object", Guid.CreateVersion7())));

        await Sql.FailsWithAsync(Sql.ForeignKeyViolation, () => Sql.ExecAsync(
            _db.App(),
            "INSERT INTO core.membership_roles (id, company_id, membership_id, role_id) VALUES (@id, @company, @membership, @role)",
            ("id", Guid.CreateVersion7()),
            ("company", companyB),
            ("membership", membershipA),
            ("role", role)));
    }

    [Fact(DisplayName = "AT-M1-16 company id change is rejected by trigger for app and owner")]
    public async Task CompanyIdChangeIsRejectedByTriggerForAppAndOwner()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var account = await TestData.AccountAsync(_db.App(), companyA);
        var connection = await TestData.ConnectionAsync(_db.App(), companyA);
        var membership = await TestData.MembershipAsync(_db.App(), companyA, await TestData.UserAsync(_db.App()));

        foreach (var connectionString in new[] { _db.App(), _db.Migrator() })
        {
            await Sql.FailsWithAsync(Sql.CompanyIdImmutable, () => Sql.ExecAsync(
                connectionString, "UPDATE crm.accounts SET company_id = @b WHERE id = @id", ("b", companyB), ("id", account)));
            await Sql.FailsWithAsync(Sql.CompanyIdImmutable, () => Sql.ExecAsync(
                connectionString, "UPDATE connect.connections SET company_id = @b WHERE id = @id", ("b", companyB), ("id", connection)));
            await Sql.FailsWithAsync(Sql.CompanyIdImmutable, () => Sql.ExecAsync(
                connectionString, "UPDATE core.memberships SET company_id = @b WHERE id = @id", ("b", companyB), ("id", membership)));
        }

        // Other columns stay updatable, and setting the same company_id is not a change.
        Assert.Equal(1, await Sql.ExecAsync(
            _db.App(), "UPDATE crm.accounts SET city = 'Fès', company_id = @a WHERE id = @id", ("a", companyA), ("id", account)));
    }

    [Fact(DisplayName = "AT-M1-16 every company owned table has not null fk scoped key index and immutability trigger")]
    public async Task EveryCompanyOwnedTableHasNotNullFkScopedKeyIndexAndImmutabilityTrigger()
    {
        // Convention check over the catalog: any table with a company_id column (audit_events excepted, see ADR-0006)
        // must have all the ADR-0004 safeguards, and every FK between two company-owned tables must pair company_id with
        // company_id (composite FK). A new table that forgets one fails here.
        var violations = await Sql.ColumnAsync(_db.Admin(), ConventionViolationsSql);

        Assert.Empty(violations);
    }

    [Fact(DisplayName = "AT-M1-16 convention check reports a single-column FK between company-owned tables")]
    public async Task ConventionCheckReportsSingleColumnForeignKeyBetweenCompanyOwnedTables()
    {
        // Negative probe: the table exists only inside this uncommitted transaction (rolled back when the connection closes).
        var violations = await Sql.ColumnAsync(
            _db.Migrator(),
            "BEGIN; " +
            "CREATE TABLE crm.convention_probe (id uuid PRIMARY KEY, company_id uuid NOT NULL REFERENCES core.companies (id), " +
            "account_id uuid CONSTRAINT fk_probe_account REFERENCES crm.accounts (id)); " +
            ConventionViolationsSql);

        Assert.Contains("crm.convention_probe: FK fk_probe_account to company-owned crm.accounts does not pair company_id with company_id", violations);
        Assert.Contains("crm.convention_probe: no company_id immutability trigger", violations);
    }
}
