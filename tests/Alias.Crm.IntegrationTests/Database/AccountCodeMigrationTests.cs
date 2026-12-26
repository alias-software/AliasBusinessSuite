using System.Text.RegularExpressions;
using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// D-40 upgrade of a database that already holds accounts, from the schema before D-40 (CRM migration <c>InitialCrm</c>). Clean
/// data is upgraded; data that breaks the new rule stops the migration, which then changes nothing.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed partial class AccountCodeMigrationTests
{
    /// <summary>The D-40 migration.</summary>
    private const string CaseMigration = "20261226201027_AccountCodeIgnoresCase";

    /// <summary>The last CRM migration before D-40.</summary>
    private const string PreviousMigration = "20261128155636_InitialCrm";

    private readonly PostgresFixture _db;

    public AccountCodeMigrationTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-14 D-40 upgrading a database with clean codes keeps every account and enforces the new rule on them")]
    public async Task CleanDataIsUpgraded()
    {
        const string Name = "alias_test_d40_clean";
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_clean");
        await PreviousSchemaAsync(Name);
        var app = _db.App(Name);
        var companyA = await TestData.CompanyAsync(app);
        var companyB = await TestData.CompanyAsync(app);
        await TestData.AccountAsync(app, companyA, "CLI-1");
        await TestData.AccountAsync(app, companyA, "\u00C91");
        await TestData.AccountAsync(app, companyA, "E\u03012"); // stored before codes were normalised
        await TestData.AccountAsync(app, companyA, null);
        await TestData.AccountAsync(app, companyA, null);
        await TestData.AccountAsync(app, companyB, "cli-1"); // another company: no collision
        var before = await AccountsAsync(Name);

        var (exitCode, output, error) = await MigrateAsync(Name);

        Assert.True(error is null, "the upgrade failed: " + error);
        Assert.Equal(0, exitCode);
        Assert.Matches("(?m)^crm: [0-9]{14}_", output);
        Assert.Equal(before, await AccountsAsync(Name));
        foreach (var taken in new[] { "cli-1", "\u00E91", "\u00E92", "e\u03012" })
        {
            await Sql.FailsWithAsync(Sql.UniqueViolation, () => TestData.AccountAsync(app, companyA, taken));
        }

        await Sql.FailsWithAsync(Sql.UniqueViolation, () => TestData.AccountAsync(app, companyB, "CLI-1"));
        await TestData.AccountAsync(app, companyA, null);
        await TestData.AccountAsync(app, companyB, "\u00E91");
    }

    [Theory(DisplayName = "AT-M1-14 D-40 codes that collide under the new rule stop the upgrade with a clear error, without customer data, and nothing changes")]
    [InlineData("case")]
    [InlineData("normalisation")]
    [InlineData("both")]
    public async Task CollidingDataStopsTheUpgrade(string kind)
    {
        string name;
        string first;
        string second;
        switch (kind)
        {
            case "case":
                name = "alias_test_d40_case";
                (first, second) = ("CLI-1", "cli-1");
                await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_case");
                break;
            case "normalisation":
                name = "alias_test_d40_nfc";
                (first, second) = ("\u00C91", "E\u03011");
                await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_nfc");
                break;
            default:
                name = "alias_test_d40_both";
                (first, second) = ("\u00C91", "e\u03011");
                await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_both");
                break;
        }

        await PreviousSchemaAsync(name);
        var app = _db.App(name);
        var clean = await TestData.CompanyAsync(app);
        await TestData.AccountAsync(app, clean, "E\u03019");
        var colliding = await TestData.CompanyAsync(app);
        await CustomerAsync(app, colliding, first);
        var other = await CustomerAsync(app, colliding, second);
        var rows = await RowsAsync(name);
        var schema = await SchemaAsync(name);

        var (exitCode, output, error) = await MigrateAsync(name);

        Assert.True(error is not null || exitCode != 0, "the upgrade accepted colliding codes: " + output);
        var text = output + Environment.NewLine + error;
        Assert.Contains("code", text, StringComparison.OrdinalIgnoreCase);
        Assert.True(
            text.Contains(colliding.ToString("D"), StringComparison.OrdinalIgnoreCase),
            "the error does not say which company to correct: " + text);
        Assert.DoesNotContain("Zerhoun", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("zerhoun-achats", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0522998877", text, StringComparison.Ordinal);
        Assert.Equal(rows, await RowsAsync(name));
        Assert.Equal(schema, await SchemaAsync(name));

        // Once an administrator has corrected the data, the same upgrade succeeds.
        await Sql.ExecAsync(app, "UPDATE crm.accounts SET code = 'CORRIGE-1' WHERE id = @id", ("id", other));
        var retry = await MigrateAsync(name);
        Assert.True(retry.Error is null, "the upgrade failed after the correction: " + retry.Error);
        Assert.Equal(0, retry.ExitCode);
        await Sql.FailsWithAsync(Sql.UniqueViolation, () => TestData.AccountAsync(app, colliding, "corrige-1"));
    }

    [Fact(DisplayName = "AT-M1-14 D-40 the upgrade can be rolled back and applied again, keeping the accounts")]
    public async Task UpgradeCanBeRolledBack()
    {
        const string Name = "alias_test_d40_down";
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_down");
        await PreviousSchemaAsync(Name);
        var schema = await SchemaAsync(Name);
        var app = _db.App(Name);
        var company = await TestData.CompanyAsync(app);
        await TestData.AccountAsync(app, company, "CLI-1");
        var accounts = await AccountsAsync(Name);
        var upgraded = await MigrateAsync(Name);
        Assert.True(upgraded.Error is null, "the upgrade failed: " + upgraded.Error);
        Assert.NotEqual(schema, await SchemaAsync(Name));

        await MigrateCrmToPreviousAsync(Name);

        Assert.Equal(schema, await SchemaAsync(Name));
        Assert.Equal(accounts, await AccountsAsync(Name));
        var again = await MigrateAsync(Name);
        Assert.True(again.Error is null, "the second upgrade failed: " + again.Error);
        Assert.Equal(accounts, await AccountsAsync(Name));
        await Sql.FailsWithAsync(Sql.UniqueViolation, () => TestData.AccountAsync(app, company, "cli-1"));
    }

    [Fact(DisplayName = "AT-M1-14 D-40 the collision error names every account to correct, and no code")]
    public async Task CollisionErrorNamesTheAccounts()
    {
        const string Name = "alias_test_d40_message";
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_message");
        await PreviousSchemaAsync(Name);
        var app = _db.App(Name);
        var companyA = await TestData.CompanyAsync(app);
        var companyB = await TestData.CompanyAsync(app);
        var colliding = new[]
        {
            await CustomerAsync(app, companyA, "Prive-1"),
            await CustomerAsync(app, companyA, "PRIVE-1"),
            await CustomerAsync(app, companyA, "prive-1"),
            await CustomerAsync(app, companyB, "\u00DF"),
            await CustomerAsync(app, companyB, "SS")
        };
        var clean = await CustomerAsync(app, companyA, "Prive-2");

        var (_, _, error) = await MigrateAsync(Name);

        Assert.NotNull(error);
        Assert.All(colliding, id => Assert.Contains(id.ToString("D"), error, StringComparison.Ordinal));
        Assert.Contains(companyA.ToString("D"), error, StringComparison.Ordinal);
        Assert.Contains(companyB.ToString("D"), error, StringComparison.Ordinal);
        Assert.Contains("2 group(s)", error, StringComparison.Ordinal);
        Assert.DoesNotContain(clean.ToString("D"), error, StringComparison.Ordinal);
        Assert.DoesNotContain("prive-", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "AT-M1-14 D-40 a code that does not fit in 30 characters in NFC stops the upgrade with a clear error and nothing changes")]
    public async Task CodeTooLongInNfcStopsTheUpgrade()
    {
        const string Name = "alias_test_d40_long";
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_long");
        await PreviousSchemaAsync(Name);
        var app = _db.App(Name);
        var company = await TestData.CompanyAsync(app);
        await TestData.AccountAsync(app, company, "E\u03019");
        var fits = await TestData.AccountAsync(app, company, new string('\u0958', 15));
        var tooLong = await CustomerAsync(app, company, new string('\u0958', 16));
        var rows = await RowsAsync(Name);
        var schema = await SchemaAsync(Name);

        var (_, _, error) = await MigrateAsync(Name);

        Assert.NotNull(error);
        Assert.Contains("30 characters", error, StringComparison.Ordinal);
        Assert.Contains(company.ToString("D"), error, StringComparison.Ordinal);
        Assert.Contains(tooLong.ToString("D"), error, StringComparison.Ordinal);
        Assert.DoesNotContain(fits.ToString("D"), error, StringComparison.Ordinal);
        Assert.DoesNotContain("\u0958", error, StringComparison.Ordinal);
        Assert.DoesNotContain("\u0915", error, StringComparison.Ordinal);
        Assert.Equal(rows, await RowsAsync(Name));
        Assert.Equal(schema, await SchemaAsync(Name));
    }

    [Fact(DisplayName = "AT-M1-14 D-40 the upgrade stores existing codes in NFC without touching updated_at, and a rollback keeps that form")]
    public async Task ExistingCodesAreStoredInNfc()
    {
        const string Name = "alias_test_d40_rewrite";
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_rewrite");
        await PreviousSchemaAsync(Name);
        var app = _db.App(Name);
        var account = await TestData.AccountAsync(app, await TestData.CompanyAsync(app), "e\u0301T-1");
        const string Code = "SELECT code FROM crm.accounts WHERE id = @id";
        const string Updated = "SELECT updated_at::text FROM crm.accounts WHERE id = @id";
        var updated = await Sql.ScalarAsync<string>(app, Updated, ("id", account));

        var (exitCode, _, error) = await MigrateAsync(Name);

        Assert.True(error is null, "the upgrade failed: " + error);
        Assert.Equal(0, exitCode);
        Assert.Equal("\u00E9T-1", await Sql.ScalarAsync<string>(app, Code, ("id", account)));
        Assert.Equal(updated, await Sql.ScalarAsync<string>(app, Updated, ("id", account)));

        await MigrateCrmToPreviousAsync(Name);

        Assert.Equal("\u00E9T-1", await Sql.ScalarAsync<string>(app, Code, ("id", account)));
    }

    [Fact(DisplayName = "AT-M1-14 D-40 the collision check lists exactly the codes the new rule refuses, special case rules included")]
    public async Task CollisionCheckAppliesTheRuleOfTheColumn()
    {
        const string Name = "alias_test_d40_check";
        await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_d40_check");
        await PreviousSchemaAsync(Name);
        var app = _db.App(Name);
        var same = new List<(string Label, Guid Company, Guid Second)>();
        var different = new List<(string Label, Guid Company)>();
        foreach (var (label, first, second, sameCode) in AccountCodeCases.Special)
        {
            var company = await TestData.CompanyAsync(app);
            await TestData.AccountAsync(app, company, first);
            var other = await TestData.AccountAsync(app, company, second);
            if (sameCode)
            {
                same.Add((label, company, other));
            }
            else
            {
                different.Add((label, company));
            }
        }

        var (_, _, error) = await MigrateAsync(Name);

        Assert.True(error is not null, "the upgrade accepted colliding codes");
        var missed = same.Where(p => !error.Contains(p.Company.ToString("D"), StringComparison.Ordinal)).Select(p => p.Label);
        var wrong = different.Where(p => error.Contains(p.Company.ToString("D"), StringComparison.Ordinal)).Select(p => p.Label);
        Assert.True(!missed.Any() && !wrong.Any(), $"missed: [{string.Join(", ", missed)}]; wrongly listed: [{string.Join(", ", wrong)}]; {error}");

        // Once the listed accounts are corrected nothing else collides: the column is no broader than the check.
        foreach (var (_, _, second) in same)
        {
            await Sql.ExecAsync(app, "UPDATE crm.accounts SET code = NULL WHERE id = @id", ("id", second));
        }

        var retry = await MigrateAsync(Name);
        Assert.True(retry.Error is null, "the upgrade failed after the correction: " + retry.Error);
    }

    /// <summary>The check is a copy of the column's expression; this catches a difference that no example code shows.</summary>
    [Fact(DisplayName = "AT-M1-14 D-40 the collision check groups by the very expression of the code_key column")]
    public async Task CollisionCheckAndColumnUseOneExpression()
    {
        await using var context = CrmDatabase.Modules.Single(m => m.Name == "crm").CreateContext(_db.Migrator());
        var assembly = context.GetService<IMigrationsAssembly>();
        var operations = assembly.CreateMigration(assembly.Migrations[CaseMigration], context.Database.ProviderName!).UpOperations;
        var column = Assert.Single(operations.OfType<AddColumnOperation>(), c => c.Name == "code_key");
        var check = Assert.Single(operations.OfType<SqlOperation>(), o => o.Sql.Contains("HAVING count(*) > 1", StringComparison.Ordinal));

        var expression = Spaces().Replace(column.ComputedColumnSql!, " ");
        Assert.Contains(
            "GROUP BY company_id, " + expression + " HAVING count(*) > 1",
            Spaces().Replace(check.Sql, " "),
            StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Roles, Core and Connect as today, CRM as it was before D-40.</summary>
    private async Task PreviousSchemaAsync(string database)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(database), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(
            _db.Migrator(database),
            CrmDatabase.Modules.Where(m => m.Name != "crm").ToList(),
            cancellationToken);
        await MigrateCrmToPreviousAsync(database);
    }

    private async Task MigrateCrmToPreviousAsync(string database)
    {
        await using var context = CrmDatabase.Modules.Single(m => m.Name == "crm").CreateContext(_db.Migrator(database));
        await context.GetService<IMigrator>().MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);
    }

    /// <summary>The operator's command, <c>db migrate</c>: exit code, printed text and the whole exception if it fails.</summary>
    private async Task<(int ExitCode, string Output, string? Error)> MigrateAsync(string database)
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal);
        settings["ConnectionStrings:AliasMigrator"] = _db.Migrator(database);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var output = new StringWriter();
        try
        {
            var exitCode = await DatabaseCommands.RunAsync(["db", "migrate"], configuration, output, TestContext.Current.CancellationToken);
            return (exitCode, output.ToString(), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (1, output.ToString(), exception.ToString());
        }
    }

    private static async Task<Guid> CustomerAsync(string app, Guid company, string code)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            app,
            """
            INSERT INTO crm.accounts (id, company_id, name, code, email, phone, source, created_at, updated_at)
            VALUES (@id, @company, 'Zerhoun Fictif SARL', @code, 'zerhoun-achats@demo.alias.example', '0522998877', 'manual', now(), now())
            """,
            ("id", id),
            ("company", company),
            ("code", code));
        return id;
    }

    /// <summary>
    /// The accounts by the columns that exist before and after the upgrade. The code is compared in NFC: whether the upgrade
    /// rewrites a decomposed code to NFC is left open, a change of case or of any other character is not.
    /// </summary>
    private Task<List<string>> AccountsAsync(string database) => Sql.ColumnAsync(
        _db.Admin(database),
        """
        SELECT json_build_array(id, company_id, name, normalize(code, NFC), ice, email, phone, city, country_code, source,
            created_at, created_by, updated_at, updated_by)::text
        FROM crm.accounts ORDER BY id
        """);

    /// <summary>Every account, byte for byte.</summary>
    private Task<List<string>> RowsAsync(string database) =>
        Sql.ColumnAsync(_db.Admin(database), "SELECT row_to_json(a)::text FROM crm.accounts a ORDER BY id");

    /// <summary>Everything in the crm schema that a migration can leave behind, and the migration history.</summary>
    private Task<List<string>> SchemaAsync(string database) => Sql.ColumnAsync(
        _db.Admin(database),
        """
        SELECT 'column ' || table_name || '.' || column_name || ' ' || data_type || ' ' || coalesce(collation_name, '-') || ' '
                || is_nullable || ' ' || is_generated AS item
        FROM information_schema.columns WHERE table_schema = 'crm'
        UNION ALL SELECT 'index ' || indexdef FROM pg_indexes WHERE schemaname = 'crm'
        UNION ALL SELECT 'constraint ' || conname || ' ' || pg_get_constraintdef(oid) FROM pg_constraint WHERE connamespace = 'crm'::regnamespace
        UNION ALL SELECT 'function ' || proname FROM pg_proc WHERE pronamespace = 'crm'::regnamespace
        UNION ALL SELECT 'collation ' || collname FROM pg_collation WHERE collnamespace = 'crm'::regnamespace
        UNION ALL SELECT 'trigger ' || tgname FROM pg_trigger WHERE tgrelid = 'crm.accounts'::regclass AND NOT tgisinternal
        UNION ALL SELECT 'extension ' || extname FROM pg_extension
        UNION ALL SELECT 'migration ' || migration_id FROM crm.__ef_migrations_crm
        ORDER BY item
        """);
}
