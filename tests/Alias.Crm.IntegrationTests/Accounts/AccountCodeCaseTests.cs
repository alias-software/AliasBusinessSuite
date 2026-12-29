using System.Globalization;
using System.Net;
using System.Text.Json;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// D-40: account codes are case-insensitive within a company. The code is stored and returned as typed after trimming and
/// Unicode NFC; the database and the API refuse the same codes. The tests pin what a client or a SQL session sees, not how the
/// comparison is implemented.
/// </summary>
public sealed class AccountCodeCaseTests
{
    private readonly PostgresFixture _db;

    public AccountCodeCaseTests(PostgresFixture db)
    {
        _db = db;
    }

    public static TheoryData<string, string, string> SameCode() => AccountCodeCases.SameCode();

    public static TheoryData<string, string, string> DifferentCodes() => AccountCodeCases.DifferentCodes();

    public static TheoryData<string> SpecialLabels() => AccountCodeCases.SpecialLabels();

    [Theory(DisplayName = "AT-M1-03 D-40 a code is stored, returned and audited as typed: trimmed and in NFC, never re-cased")]
    [InlineData("  Cli-aBc ", "Cli-aBc")]
    [InlineData("\u00E9T\u00C9-1", "\u00E9T\u00C9-1")]
    [InlineData(" E\u0301t\u00E9-1 ", "\u00C9t\u00E9-1")]
    [InlineData("\u01301\u0131", "\u01301\u0131")]
    [InlineData("\u00DF-\uFF21", "\u00DF-\uFF21")]
    public async Task CodeIsKeptAsTyped(string sent, string expected)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", sent));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            Assert.Equal(expected, json.RootElement.GetProperty("code").GetString());
        }

        Assert.Equal(expected, (await AccountsApi.AccountAsync(_db.App(), id))!.Code);
        using (var read = await AccountsApi.GetAsync(s.Client, s.Company, id))
        using (var readJson = await Api.AssertOkJsonAsync(read))
        {
            Assert.Equal(expected, readJson.RootElement.GetProperty("code").GetString());
        }

        var audit = Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
        using var changes = JsonDocument.Parse(audit.Changes!);
        Assert.Equal(expected, changes.RootElement.GetProperty("code").GetProperty("after").GetString());
    }

    [Theory(DisplayName = "AT-M1-10 D-40 the same code in another case or normalisation gives 409 duplicate-code on code and writes nothing")]
    [MemberData(nameof(SameCode))]
    public async Task SameCodeIgnoringCaseIs409(string label, string first, string second)
    {
        Assert.NotNull(label);
        await using var s = await AccountsApi.SalesRepAsync(_db);
        const string FirstName = "Compte premier synth\u00E9tique";
        Guid firstId;
        using (var created = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(FirstName).With("code", first)))
        {
            var (json, id, _) = await AccountsApi.AssertCreatedAsync(created);
            json.Dispose();
            firstId = id;
        }

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", second));

        using var problem = await Api.AssertProblemAsync(response, AccountsContract.Problems.DuplicateCode);
        AccountsApi.AssertErrorList(problem.RootElement, new FieldError("code", AccountsContract.FieldKeys.CodeDuplicate));
        var text = problem.RootElement.GetRawText();
        Assert.DoesNotContain(firstId.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Compte premier", text, StringComparison.Ordinal);
        var only = Assert.Single(await AccountsApi.AccountsInAsync(_db.App(), s.Company));
        Assert.Equal(firstId, only.Id);
        Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
    }

    [Theory(DisplayName = "AT-M1-10 D-40 the database itself refuses the same code in another case or normalisation (23505)")]
    [MemberData(nameof(SameCode))]
    public async Task DatabaseRefusesSameCodeIgnoringCase(string label, string first, string second)
    {
        Assert.True(
            await AccountCodeCases.DatabaseRefusesAsync(_db.App(), first, second),
            label + ": plain SQL stored both codes in one company");
    }

    [Fact(DisplayName = "AT-M1-10 D-40 the database refuses changing a code to another account's code in another case, and allows re-casing its own")]
    public async Task DatabaseChecksUpdatesToo()
    {
        var company = await TestData.CompanyAsync(_db.App());
        await TestData.AccountAsync(_db.App(), company, "UPD-1");
        var second = await TestData.AccountAsync(_db.App(), company, "UPD-2");
        const string Update = "UPDATE crm.accounts SET code = @code WHERE id = @id";

        Assert.Equal(1, await Sql.ExecAsync(_db.App(), Update, ("code", "upd-2"), ("id", second)));
        Assert.Equal("upd-2", await Sql.ScalarAsync<string>(_db.App(), "SELECT code FROM crm.accounts WHERE id = @id", ("id", second)));

        await Sql.FailsWithAsync(Sql.UniqueViolation, () => Sql.ExecAsync(_db.App(), Update, ("code", "upd-1"), ("id", second)));
    }

    [Theory(DisplayName = "AT-M1-10 D-40 codes that differ by more than case or normalisation stay two codes")]
    [MemberData(nameof(DifferentCodes))]
    public async Task DifferentCodesAreBothCreated(string label, string first, string second)
    {
        Assert.NotNull(label);
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var one = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", first));
        using var two = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", second));

        (await AccountsApi.AssertCreatedAsync(one)).Body.Dispose();
        (await AccountsApi.AssertCreatedAsync(two)).Body.Dispose();
        Assert.False(await AccountCodeCases.DatabaseRefusesAsync(_db.App(), first, second), label + ": refused by the database");
    }

    [Theory(DisplayName = "AT-M1-10 D-40 sharp s, final sigma, long s and other full case foldings are the same code, Turkish i and dotless i are not, for the API and the database")]
    [MemberData(nameof(SpecialLabels))]
    public async Task SpecialCaseRules(string label)
    {
        var (_, first, second, sameCode) = AccountCodeCases.Special.Single(c => c.Label == label);
        foreach (var (stored, sent) in new[] { (first, second), (second, first) })
        {
            Assert.True(
                sameCode == await AccountCodeCases.DatabaseRefusesAsync(_db.App(), stored, sent),
                label + ": the database " + (sameCode ? "stored both codes" : "refused two different codes"));
            await using var s = await AccountsApi.SalesRepAsync(_db);
            await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Compte existant", stored);

            using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", sent));

            if (sameCode)
            {
                using var problem = await Api.AssertProblemAsync(response, AccountsContract.Problems.DuplicateCode);
            }
            else
            {
                (await AccountsApi.AssertCreatedAsync(response)).Body.Dispose();
            }
        }
    }

    [Fact(DisplayName = "AT-M1-10 D-40 under a Turkish server culture I and i are still the same letter and codes are not re-cased")]
    public async Task ServerCultureDoesNotMatter()
    {
        var filter = new CultureFilter("tr-TR");
        await using var s = await AccountsApi.SalesRepAsync(_db, services => services.AddSingleton<IStartupFilter>(filter));

        using (var first = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "IiCLI-1")))
        {
            var (json, _, _) = await AccountsApi.AssertCreatedAsync(first);
            using (json)
            {
                Assert.Equal("IiCLI-1", json.RootElement.GetProperty("code").GetString());
            }
        }

        using var second = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "iIcli-1"));

        Assert.True(filter.Requests > 0, "the culture was never set");
        using var problem = await Api.AssertProblemAsync(second, AccountsContract.Problems.DuplicateCode);
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-10 D-40 the same code in another case is allowed in another company, and a 409 does not reveal that company")]
    public async Task OtherCompanyIsIndependent()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var other = await TestData.CompanyAsync(_db.App());
        var foreign = await AccountsApi.SeedAccountAsync(_db.App(), other, "Compte \u00E9tranger", "Partage-1");

        using (var created = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "PARTAGE-1")))
        {
            (await AccountsApi.AssertCreatedAsync(created)).Body.Dispose();
        }

        using var duplicate = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "partage-1"));

        using var problem = await Api.AssertProblemAsync(duplicate, AccountsContract.Problems.DuplicateCode);
        var text = problem.RootElement.GetRawText();
        Assert.DoesNotContain(foreign.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(other.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Partage-1", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), other));
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-10 D-40 a create waits for an uncommitted account with the code in another case, then answers 409, never a 500")]
    public async Task UncommittedOtherCaseDecides()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await using var other = new NpgsqlConnection(_db.App());
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await other.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO crm.accounts (id, company_id, name, code, country_code, source, created_at, updated_at)
            VALUES (@id, @company, 'Concurrent', 'WAIT-1', 'MA', 'manual', now(), now())
            """,
            other,
            transaction))
        {
            insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insert.Parameters.AddWithValue("company", s.Company);
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        // The application cannot see the uncommitted row: only the database can decide.
        var pending = AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "wait-1"), AccountsApi.NewKey());
        while (!pending.IsCompleted
            && await Sql.ScalarAsync<long>(
                _db.Admin(),
                "SELECT count(*) FROM pg_stat_activity WHERE @blocker = ANY(pg_blocking_pids(pid))",
                ("blocker", other.ProcessID)) == 0)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        await transaction.CommitAsync(TestContext.Current.CancellationToken);
        using var response = await pending;

        using var problem = await Api.AssertProblemAsync(response, AccountsContract.Problems.DuplicateCode);
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
        Assert.Empty(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-10 D-40 eight concurrent creates of one code in different cases give one 201 and seven 409")]
    public async Task ConcurrentCasesGiveOne201()
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var codes = new[]
        {
            "RACE-\u00C9", "race-\u00E9", "Race-\u00C9", "rACE-\u00E9", "RACE-E\u0301", "race-e\u0301", "RaCe-\u00E9", "raCE-\u00C9"
        };
        var clients = codes.Select(_ => s.Host.NewClient()).ToList();
        clients.ForEach(c => c.ImportSession(s.Client));
        var responses = await Task.WhenAll(clients.Select((c, i) => AccountsApi.CreateAsync(c, s.Company, AccountsApi.Body().With("code", codes[i]), AccountsApi.NewKey())));
        try
        {
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
            foreach (var conflict in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            {
                using var problem = await Api.AssertProblemAsync(conflict, AccountsContract.Problems.DuplicateCode);
            }

            Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
            Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }

            clients.ForEach(c => c.Dispose());
        }
    }

    [Theory(DisplayName = "AT-M1-04 D-40 the code length is counted on the stored NFC value, and a code whose folded form is longer still fits")]
    [InlineData("30 decomposed letters (60 code points sent)", "e\u0301", 30, "\u00E9")]
    [InlineData("30 sharp s (folds to 60)", "\u00DF", 30, "\u00DF")]
    [InlineData("30 iota with dialytika and tonos (folds to 90)", "\u0390", 30, "\u0390")]
    [InlineData("15 qa (NFC expands to 30)", "\u0958", 15, "\u0915\u093C")]
    public async Task LongestCodesAreAccepted(string label, string unit, int count, string stored)
    {
        Assert.NotNull(label);
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", AccountsApi.Repeat(unit, count)));

        var (json, _, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            Assert.Equal(AccountsApi.Repeat(stored, count), json.RootElement.GetProperty("code").GetString());
        }
    }

    [Fact(DisplayName = "AT-M1-04 D-40 a code that NFC makes longer than 30 is a max_length 400, never a 500")]
    public async Task CodeTooLongAfterNfcIs400()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", AccountsApi.Repeat("\u0958", 16)));

        using var problem = await AccountsApi.AssertValidationAsync(
            response,
            new FieldError("code", AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.CodeMax));
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Theory(DisplayName = "AT-M1-20 D-40 the same key with a body that differs only by the code's case or normalisation is still another request (422)")]
    [InlineData("IDEM-1", "idem-1")]
    [InlineData("\u00C9-1", "E\u0301-1")]
    public async Task IdempotencyStaysCaseSensitive(string first, string second)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var key = AccountsApi.NewKey();
        var body = AccountsApi.Body("Compte idempotent").With("code", first);
        string firstText;
        using (var created = await AccountsApi.CreateAsync(s.Client, s.Company, body, key))
        {
            var (json, _, text) = await AccountsApi.AssertCreatedAsync(created);
            json.Dispose();
            firstText = text;
        }

        using (var other = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body("Compte idempotent").With("code", second), key))
        {
            using var problem = await Api.AssertProblemAsync(other, AccountsContract.Problems.IdempotencyKeyReused);
        }

        using var replay = await AccountsApi.CreateAsync(s.Client, s.Company, body, key);
        var (replayed, _, replayText) = await AccountsApi.AssertCreatedAsync(replay);
        replayed.Dispose();
        Assert.Equal(firstText, replayText);
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-20 D-40 a 409 for the code in another case releases the key")]
    public async Task ConflictReleasesTheKey()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Compte existant", "PRIS-1");
        var key = AccountsApi.NewKey();

        using (var duplicate = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "pris-1"), key))
        {
            using var problem = await Api.AssertProblemAsync(duplicate, AccountsContract.Problems.DuplicateCode);
        }

        Assert.Empty(await AccountsApi.IdempotencyRowsAsync(_db.Admin(), key));
        using var valid = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "libre-1"), key);
        (await AccountsApi.AssertCreatedAsync(valid)).Body.Dispose();
    }

    [Theory(DisplayName = "AT-M1-05 D-40 the search finds a code whatever the case of the code or of the search")]
    [InlineData("Srch-\u00C9I1", "SRCH-\u00C9I1")]
    [InlineData("Srch-\u00C9I1", "srch-\u00E9i1")]
    [InlineData("Srch-\u00C9I1", "h-\u00E9I")]
    [InlineData("SrchE\u0301-1", "srch\u00E9")]
    public async Task SearchFindsTheCode(string code, string search)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        using (var created = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body("Compte cherch\u00E9").With("code", code)))
        {
            (await AccountsApi.AssertCreatedAsync(created)).Body.Dispose();
        }

        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "Autre compte", "AUTRE-1");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString(search));

        using var json = await Api.AssertOkJsonAsync(response);
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Compte cherch\u00E9", item.GetProperty("name").GetString());
    }

    [Fact(DisplayName = "AT-M1-05 D-40 a decomposed search finds a code stored in NFC, and names in either form")]
    public async Task DecomposedSearchFindsTheCode()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "A code", "\u00C9T-1");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "B \u00E9t\u00E9");
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "C e\u0301te\u0301"); // names are stored as typed
        await AccountsApi.SeedAccountAsync(_db.App(), s.Company, "D ete", "ET-1");

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString("e\u0301t"));

        using var json = await Api.AssertOkJsonAsync(response);
        var names = json.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString());
        Assert.Equal("A code|B \u00E9t\u00E9|C e\u0301te\u0301", string.Join('|', names));
    }

    /// <summary>Runs every request under the given culture, as a server configured for that language would.</summary>
    private sealed class CultureFilter : IStartupFilter
    {
        private readonly CultureInfo _culture;

        private int _requests;

        public CultureFilter(string culture)
        {
            _culture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal("\u0131", "I".ToLower(_culture)); // real Turkish rules, not an invariant fallback
        }

        public int Requests => Volatile.Read(ref _requests);

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (_, run) =>
            {
                CultureInfo.CurrentCulture = _culture;
                CultureInfo.CurrentUICulture = _culture;
                Interlocked.Increment(ref _requests);
                await run();
            });
            next(app);
        };
    }
}
