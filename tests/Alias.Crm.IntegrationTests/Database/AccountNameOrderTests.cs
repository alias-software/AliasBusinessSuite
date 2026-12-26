using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// The account list is alphabetical for French, English and Arabic names, the same whatever the locale of the database, and
/// stable from page to page. Each database is created here, in one locale. Names are synthetic.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class AccountNameOrderTests
{
    private const string CLocale = "alias_test_sort_c";

    private const string English = "alias_test_sort_en";

    private const string Turkish = "alias_test_sort_tr";

    private const string Plan = "alias_test_sort_plan";

    /// <summary>The expected order. Neighbours differ in one thing: a letter, an accent, the case, a digit or the script.</summary>
    private static readonly string[] Alphabetical =
    [
        "(Zeta) Conseil",
        "10 Rives",
        "2 Rives",
        "atlas Transport",
        "Atlas Transport",
        "Cedre",
        "c\u00E8dre",
        "C\u00E8dre",
        "Coquille",
        "Coquille",
        "Cote d'Or",
        "C\u00F4te Ouest",
        "\u00C9cureuil",
        "Ibis",
        "igloo",
        "\u0131rmak", // dotless i: a Turkish order puts it before every i
        "L'Oasis",
        "La Rose",
        "\u0152uvre",
        "Zellige",
        "\u0623\u0645\u0644", // Amal, with a hamza on the alef
        "\u0628\u064A\u062A", // Bayt
        "\u0632\u064A\u062A\u0648\u0646", // Zaytoun
        "\u0645\u064E\u0643\u062A\u0628", // Maktab, with a vowel mark
        "\u0645\u0643\u062A\u0628\u0629" // Maktaba
    ];

    private readonly PostgresFixture _db;

    public AccountNameOrderTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-05 the account list is alphabetical in French, English and Arabic whatever the locale of the database")]
    [InlineData(CLocale)]
    [InlineData(English)]
    [InlineData(Turkish)]
    public async Task ListIsAlphabeticalInEveryDatabaseLocale(string database)
    {
        await CreateAsync(database);
        var app = _db.App(database);
        await using var s = await SessionAsync(app);

        // Created last to first: neither the ids nor the order of creation give the expected list.
        foreach (var name in Alphabetical.Reverse())
        {
            await T05.SeedAccountAsync(app, s.Company, name);
        }

        var all = await PageAsync(s, 1, T05Contract.PageSizeMax);
        Assert.Equal(Alphabetical, all.Select(a => a.Name));
        await AssertSamePagesAsync(s, all);

        // A search keeps the order.
        using var found = await T05.ListAsync(s.Client, s.Company, "?search=dre");
        using var json = await Api.AssertOkJsonAsync(found);
        Assert.Equal(["Cedre", "c\u00E8dre", "C\u00E8dre"], Read(json).Select(a => a.Name));
    }

    [Fact(DisplayName = "AT-M1-05 accounts with the same name are neither lost nor repeated from page to page")]
    public async Task EqualNamesAreStableAcrossPages()
    {
        await using var s = await T05.SalesRepAsync(_db);
        for (var i = 0; i < 7; i++)
        {
            await T05.SeedAccountAsync(_db.App(), s.Company, "\u00C9cureuil", id: Guid.NewGuid());
        }

        // The same visible name in another Unicode form, and the neighbours of the group.
        await T05.SeedAccountAsync(_db.App(), s.Company, "E\u0301cureuil");
        await T05.SeedAccountAsync(_db.App(), s.Company, "Zellige");
        await T05.SeedAccountAsync(_db.App(), s.Company, "Cedre");

        var all = await PageAsync(s, 1, T05Contract.PageSizeMax);

        Assert.Equal(10, all.Count);
        Assert.Equal("Cedre", all[0].Name);
        Assert.Equal("Zellige", all[^1].Name);
        var same = all.Where(a => a.Name == "\u00C9cureuil").Select(a => a.Id.ToString("D")).ToList();
        Assert.Equal(same.Order(StringComparer.Ordinal), same);
        await AssertSamePagesAsync(s, all);
    }

    [Fact(DisplayName = "AT-M1-05 the query of the account list reads its page from the index, in order, without a sort")]
    public async Task ListReadsItsOrderFromTheIndex()
    {
        await CreateAsync(Plan);
        var app = _db.App(Plan);
        var capture = new ListQueryCapture();
        await using var s = await SessionAsync(app, services =>
            services.ConfigureDbContext<CrmDbContext>(options => options.AddInterceptors(capture)));
        foreach (var company in new[] { s.Company, await TestData.CompanyAsync(app) })
        {
            await Sql.ExecAsync(
                app,
                """
                INSERT INTO crm.accounts (id, company_id, name, source, created_at, updated_at)
                SELECT gen_random_uuid(), @company, 'Client ' || md5(n::text), 'manual', now(), now() FROM generate_series(1, 3000) n
                """,
                ("company", company));
        }

        await Sql.ExecAsync(_db.Admin(Plan), "ANALYZE crm.accounts");
        await PageAsync(s, 2, T05Contract.DefaultPageSize);

        // The query the endpoint really sent, company filter included; no planner setting is changed.
        var query = Assert.Single(capture.Queries);
        var plan = await ExplainAsync(app, query);

        TestContext.Current.TestOutputHelper?.WriteLine(query.Sql + "\n" + plan);
        Assert.Contains("ix_accounts_company_id_name_id", plan, StringComparison.Ordinal);
        Assert.Matches("Index Cond: .*company_id", plan);
        Assert.DoesNotContain("Sort", plan, StringComparison.Ordinal);
    }

    private static async Task AssertSamePagesAsync(T05Session s, List<(Guid Id, string Name)> all)
    {
        foreach (var size in new[] { 1, 2, 3 })
        {
            var paged = new List<(Guid Id, string Name)>();
            for (var page = 1; paged.Count < all.Count; page++)
            {
                var items = await PageAsync(s, page, size);
                Assert.NotEmpty(items);
                paged.AddRange(items);
            }

            Assert.Equal(all, paged);
        }
    }

    private static async Task<List<(Guid Id, string Name)>> PageAsync(T05Session s, int page, int pageSize)
    {
        var query = string.Create(CultureInfo.InvariantCulture, $"?page={page}&pageSize={pageSize}");
        using var response = await T05.ListAsync(s.Client, s.Company, query);
        using var json = await Api.AssertOkJsonAsync(response);
        return Read(json);
    }

    private static List<(Guid Id, string Name)> Read(System.Text.Json.JsonDocument page) =>
        page.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("id").GetGuid(), i.GetProperty("name").GetString()!))
            .ToList();

    private static async Task<string> ExplainAsync(string app, CapturedQuery query)
    {
        await using var connection = new NpgsqlConnection(app);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN " + query.Sql;
        foreach (var parameter in query.Parameters)
        {
            command.Parameters.Add(parameter);
        }

        var plan = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            plan.Add(reader.GetString(0));
        }

        return string.Join('\n', plan);
    }

    /// <summary>A signed-in sales representative of a new company, on a host of this database.</summary>
    private static async Task<T05Session> SessionAsync(string app, Action<IServiceCollection>? testServices = null)
    {
        var company = await TestData.CompanyAsync(app);
        var user = await AuthData.UserAsync(app, (company, await T05.SalesRepRoleAsync(app)));

        // Test data only: AuthData upper-cases the login with the database locale, Identity with the invariant culture.
        await Sql.ExecAsync(
            app,
            "UPDATE core.users SET normalized_user_name = upper(user_name COLLATE \"C\"), normalized_email = upper(email COLLATE \"C\") WHERE id = @id",
            ("id", user.Id));
        var host = new CrmHost(app, testServices);
        var client = host.NewClient();
        await client.StartSessionAsync(user);
        return new T05Session(host, client, user, company);
    }

    private async Task CreateAsync(string database)
    {
        // The second value is the premise: how the database itself orders two names.
        switch (database)
        {
            case CLocale:
                await Sql.ExecAsync(
                    _db.Admin(),
                    "CREATE DATABASE alias_test_sort_c TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER libc LOCALE 'C'");
                Assert.True(await Sql.ScalarAsync<bool>(_db.Admin(database), "SELECT 'Zellige' < 'atlas'"));
                break;
            case English:
                await Sql.ExecAsync(
                    _db.Admin(),
                    "CREATE DATABASE alias_test_sort_en TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER libc LOCALE 'en_US.utf8'");
                Assert.Equal(
                    "en_US.utf8",
                    await Sql.ScalarAsync<string>(_db.Admin(database), "SELECT datcollate::text FROM pg_database WHERE datname = current_database()"));
                break;
            case Turkish:
                await Sql.ExecAsync(
                    _db.Admin(),
                    "CREATE DATABASE alias_test_sort_tr TEMPLATE template0 ENCODING 'UTF8' LOCALE_PROVIDER icu ICU_LOCALE 'tr-TR' LOCALE 'C'");
                Assert.True(await Sql.ScalarAsync<bool>(_db.Admin(database), "SELECT U&'\\0131rmak' < 'ibis'"));
                break;
            case Plan:
                await Sql.ExecAsync(_db.Admin(), "CREATE DATABASE alias_test_sort_plan");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(database), database, "Unknown database.");
        }

        var cancellationToken = TestContext.Current.CancellationToken;
        await DatabaseRoleProvisioner.ProvisionAsync(_db.Admin(database), _db.Passwords, cancellationToken);
        await ModuleMigrator.MigrateAsync(_db.Migrator(database), CrmDatabase.Modules, cancellationToken);
    }

    private sealed record CapturedQuery(string Sql, IReadOnlyList<NpgsqlParameter> Parameters);

    /// <summary>Keeps the ordered queries of the CRM context.</summary>
    private sealed class ListQueryCapture : DbCommandInterceptor
    {
        public ConcurrentQueue<CapturedQuery> Queries { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            if (command.CommandText.Contains("ORDER BY", StringComparison.Ordinal))
            {
                Queries.Enqueue(new CapturedQuery(
                    command.CommandText,
                    command.Parameters.Cast<NpgsqlParameter>().Select(p => p.Clone()).ToList()));
            }

            return ValueTask.FromResult(result);
        }
    }
}
