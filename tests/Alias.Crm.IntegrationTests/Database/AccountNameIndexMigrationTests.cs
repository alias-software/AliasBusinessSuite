using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// Upgrade of a database that already holds accounts to the index in the list's order: up, down and up again. Only the index
/// changes: not the accounts, the column and its collation, or anyone's rights.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class AccountNameIndexMigrationTests
{
    /// <summary>The last CRM migration before this one (D-40).</summary>
    private const string PreviousMigration = "20261226201027_AccountCodeIgnoresCase";

    private const string OldIndex = "index CREATE INDEX ix_accounts_company_id_name ON crm.accounts USING btree (company_id, name)";

    private const string NewIndex =
        "index CREATE INDEX ix_accounts_company_id_name_id ON crm.accounts USING btree (company_id, name COLLATE \"und-x-icu\", id)";

    private readonly PostgresFixture _db;

    public AccountNameIndexMigrationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-14 the upgrade to the name order changes one index only, and can be rolled back and applied again")]
    public async Task UpDownAndUpAgain()
    {
        const string Name = "alias_test_sort_upgrade";
        var cancellationToken = TestContext.Current.CancellationToken;
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_sort_upgrade");
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(Name), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(
            _db.Migrator(Name),
            CrmDatabase.Modules.Where(m => m.Name != "crm").ToList(),
            cancellationToken);
        await MigrateCrmToPreviousAsync(Name);
        var app = _db.App(Name);
        var company = await TestData.CompanyAsync(app);
        foreach (var code in new[] { "CLI-1", "CLI-2", null, null })
        {
            await TestData.AccountAsync(app, company, code); // four times the same name
        }

        var schema = await SchemaAsync(Name);
        var rows = await RowsAsync(Name);
        Assert.Contains(OldIndex, schema);

        await ModuleMigrator.MigrateAsync(_db.Migrator(Name), CrmDatabase.Modules, cancellationToken);

        var upgraded = await SchemaAsync(Name);
        Assert.Equal([OldIndex], schema.Except(upgraded));
        Assert.Equal([NewIndex], upgraded.Except(schema));
        Assert.Equal(rows, await RowsAsync(Name));

        await MigrateCrmToPreviousAsync(Name);

        Assert.Equal(schema, await SchemaAsync(Name));
        Assert.Equal(rows, await RowsAsync(Name));

        await ModuleMigrator.MigrateAsync(_db.Migrator(Name), CrmDatabase.Modules, cancellationToken);

        Assert.Equal(upgraded, await SchemaAsync(Name));
        Assert.Equal(rows, await RowsAsync(Name));
        await TestData.AccountAsync(app, company, "CLI-3");
        await Sql.FailsWithAsync(Sql.UniqueViolation, () => TestData.AccountAsync(app, company, "cli-1"));
    }

    private async Task MigrateCrmToPreviousAsync(string database)
    {
        await using var context = CrmDatabase.Modules.Single(m => m.Name == "crm").CreateContext(_db.Migrator(database));
        await context.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);
    }

    private Task<List<string>> RowsAsync(string database) =>
        Sql.ColumnAsync(_db.Admin(database), "SELECT row_to_json(a)::text FROM crm.accounts a ORDER BY id");

    /// <summary>The columns, collations, indexes, constraints, triggers and rights of the crm schema.</summary>
    private Task<List<string>> SchemaAsync(string database) => Sql.ColumnAsync(
        _db.Admin(database),
        """
        SELECT 'column ' || table_name || '.' || column_name || ' ' || data_type || ' ' || coalesce(collation_name, '-') || ' '
                || is_nullable || ' ' || is_generated AS item
        FROM information_schema.columns WHERE table_schema = 'crm'
        UNION ALL SELECT 'index ' || indexdef FROM pg_indexes WHERE schemaname = 'crm'
        UNION ALL SELECT 'constraint ' || conname || ' ' || pg_get_constraintdef(oid) FROM pg_constraint WHERE connamespace = 'crm'::regnamespace
        UNION ALL SELECT 'trigger ' || tgname FROM pg_trigger WHERE tgrelid = 'crm.accounts'::regclass AND NOT tgisinternal
        UNION ALL SELECT 'collation ' || collname FROM pg_collation WHERE collnamespace = 'crm'::regnamespace
        UNION ALL SELECT 'extension ' || extname FROM pg_extension
        UNION ALL SELECT 'schema rights ' || coalesce(nspacl::text, '-') FROM pg_namespace WHERE nspname = 'crm'
        UNION ALL SELECT 'rights ' || relname || ' ' || coalesce(relacl::text, '-') FROM pg_class WHERE relnamespace = 'crm'::regnamespace
            AND relkind IN ('r', 'S')
        UNION ALL SELECT 'column rights ' || attrelid::regclass::text || '.' || attname || ' ' || attacl::text FROM pg_attribute
            WHERE attacl IS NOT NULL AND attrelid IN (SELECT oid FROM pg_class WHERE relnamespace = 'crm'::regnamespace)
        ORDER BY item
        """);
}
