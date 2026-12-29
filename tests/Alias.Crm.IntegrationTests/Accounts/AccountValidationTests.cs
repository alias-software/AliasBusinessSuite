using System.Globalization;
using System.Net;
using System.Text.Json;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// AT-M1-04 (integration part): every row of the T05 brief item 4 table returns the exact status, slug, problem key, field
/// path, field key and params (D-34 snake_case keys, list-form errors), nothing is written, and the special cases of the
/// acceptance criteria (Arabic-Indic and full-width ICE digits, ICE leading zeros, one-emoji name, U+0000, lower-case
/// country, XX, EH, code-point lengths with U+20000). Real host, PostgreSQL 18.
/// </summary>
public sealed class AccountValidationTests
{
    private readonly PostgresFixture _db;

    public AccountValidationTests(PostgresFixture db)
    {
        _db = db;
    }

    public static TheoryData<string, string?, string, string, string?, int?> InvalidBodies()
    {
        var data = new TheoryData<string, string?, string, string, string?, int?>();
        // case label, JSON member to set (null = remove "name"), value, expected field, param, param value
        data.Add("name missing", null, string.Empty, AccountsContract.FieldKeys.Required, null, null);
        data.Add("name blank", "name", "   ", AccountsContract.FieldKeys.Required, null, null);
        data.Add("name too short", "name", "A", AccountsContract.FieldKeys.MinLength, AccountsContract.Params.Min, AccountsContract.NameMin);
        data.Add("name one emoji", "name", AccountsApi.Emoji, AccountsContract.FieldKeys.MinLength, AccountsContract.Params.Min, AccountsContract.NameMin);
        data.Add("name one astral", "name", AccountsApi.Astral, AccountsContract.FieldKeys.MinLength, AccountsContract.Params.Min, AccountsContract.NameMin);
        data.Add("name too long", "name", new string('n', AccountsContract.NameMax + 1), AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.NameMax);
        data.Add("name too long astral", "name", AccountsApi.Repeat(AccountsApi.Astral, AccountsContract.NameMax + 1), AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.NameMax);
        data.Add("code too long", "code", new string('c', AccountsContract.CodeMax + 1), AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.CodeMax);
        data.Add("code too long astral", "code", AccountsApi.Repeat(AccountsApi.Astral, AccountsContract.CodeMax + 1), AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.CodeMax);
        data.Add("phone too long", "phone", new string('1', AccountsContract.PhoneMax + 1), AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.PhoneMax);
        data.Add("phone too long astral", "phone", AccountsApi.Repeat(AccountsApi.Astral, AccountsContract.PhoneMax + 1), AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.PhoneMax);
        data.Add("city too long", "city", new string('v', AccountsContract.CityMax + 1), AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.CityMax);
        data.Add("email too long", "email", LongEmail(AccountsContract.EmailMax + 1), AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.EmailMax);
        data.Add("ice too short", "ice", "12345678901234", AccountsContract.FieldKeys.Ice, null, null);
        data.Add("ice too long", "ice", "1234567890123456", AccountsContract.FieldKeys.Ice, null, null);
        data.Add("ice letters", "ice", "12345678901234A", AccountsContract.FieldKeys.Ice, null, null);
        data.Add("ice arabic-indic digits", "ice", "\u0660\u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0668\u0669\u0660\u0661\u0662\u0663\u0664", AccountsContract.FieldKeys.Ice, null, null);
        data.Add("ice extended arabic-indic digits", "ice", "\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9\u06F0\u06F1\u06F2\u06F3\u06F4", AccountsContract.FieldKeys.Ice, null, null);
        data.Add("ice full-width digits", "ice", "\uFF10\uFF11\uFF12\uFF13\uFF14\uFF15\uFF16\uFF17\uFF18\uFF19\uFF10\uFF11\uFF12\uFF13\uFF14", AccountsContract.FieldKeys.Ice, null, null);
        data.Add("email no at", "email", "pas-une-adresse", AccountsContract.FieldKeys.Email, null, null);
        data.Add("email no dot", "email", "achats@atlas", AccountsContract.FieldKeys.Email, null, null);
        data.Add("email space", "email", "ach ats@atlas.example", AccountsContract.FieldKeys.Email, null, null);
        data.Add("country unknown XX", "countryCode", "XX", AccountsContract.FieldKeys.CountryCode, null, null);
        data.Add("country UK is not ISO", "countryCode", "UK", AccountsContract.FieldKeys.CountryCode, null, null);
        data.Add("country three letters", "countryCode", "MAR", AccountsContract.FieldKeys.CountryCode, null, null);
        data.Add("name with U+0000", "name", "Atlas\u0000Négoce", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("name with BEL", "name", "Atlas\u0007Négoce", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("name with inner tab", "name", "Atlas\tNégoce", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("name with DEL", "name", "Atlas\u007FNégoce", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("name with C1", "name", "Atlas\u009FNégoce", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("city with U+0000", "city", "Ra\u0000bat", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("code with line feed", "code", "CLI\n01", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("phone with U+0000", "phone", "0522\u0000", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("email with U+0000", "email", "a\u0000b@atlas.example", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        data.Add("ice with U+0000", "ice", "00123456700008\u0000", AccountsContract.FieldKeys.InvalidCharacters, null, null);
        return data;
    }

    [Theory(DisplayName = "AT-M1-04 an invalid create body returns 400 validation-failed with the pinned field path, key and params and writes nothing")]
    [MemberData(nameof(InvalidBodies))]
    public async Task InvalidBodyIs400WithFieldError(string label, string? member, string value, string fieldKey, string? param, int? limit)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var body = AccountsApi.Body();
        if (member is null)
        {
            body.Remove("name");
        }
        else
        {
            body[member] = value;
        }

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, body, idempotencyKey: AccountsApi.NewKey());

        var field = member ?? "name";
        using var problem = await AccountsApi.AssertValidationAsync(response, new FieldError(field, fieldKey, param, limit));
        Assert.True(await AccountsApi.AccountCountAsync(_db.App(), s.Company) == 0, label + ": an account was written");
        Assert.Empty(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-04 several invalid fields give one list entry per field")]
    public async Task SeveralInvalidFieldsGiveOneEntryEach()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var body = AccountsApi.Body("A").With("email", "pas-une-adresse").With("countryCode", "XX").With("ice", "123");

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, body);

        using var problem = await AccountsApi.AssertValidationAsync(
            response,
            new FieldError("name", AccountsContract.FieldKeys.MinLength, AccountsContract.Params.Min, AccountsContract.NameMin),
            new FieldError("email", AccountsContract.FieldKeys.Email),
            new FieldError("countryCode", AccountsContract.FieldKeys.CountryCode),
            new FieldError("ice", AccountsContract.FieldKeys.Ice));
    }

    [Theory(DisplayName = "AT-M1-04 a malformed or unreadable JSON body returns 400 validation-failed with messageKey validation.malformed_body")]
    [InlineData("{")]
    [InlineData("{\"name\": }")]
    [InlineData("[\"Atlas\"]")]
    [InlineData("{\"name\": 123}")]
    [InlineData("{\"name\": \"Atlas\", \"code\": {\"x\": 1}}")]
    public async Task MalformedBodyIs400(string json)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateRawAsync(s.Client, s.Company, json);

        using var problem = await Api.AssertProblemAsync(response, AccountsContract.Problems.MalformedBody);
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-04 a name with an unpaired surrogate escape is a 400 validation-failed, never a 500")]
    public async Task UnpairedSurrogateIs400()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateRawAsync(s.Client, s.Company, "{\"name\": \"Atlas\\uD800N\\u00e9goce\"}");

        using var problem = await Api.AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(AuthContract.ProblemTypePrefix + "validation-failed", problem.RootElement.GetProperty("type").GetString());
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-04 a duplicate code in the company returns 409 duplicate-code with crm.accounts.code_duplicate on code")]
    public async Task DuplicateCodeIs409OnCode()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        using (var first = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "CLI-0042")))
        {
            (await AccountsApi.AssertCreatedAsync(first)).Body.Dispose();
        }

        // Trimmed before the uniqueness check.
        using var second = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "  CLI-0042 "));

        using var problem = await Api.AssertProblemAsync(second, AccountsContract.Problems.DuplicateCode);
        AccountsApi.AssertErrorList(problem.RootElement, new FieldError("code", AccountsContract.FieldKeys.CodeDuplicate));
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-04 an ICE with leading zeros round-trips unchanged")]
    public async Task IceLeadingZerosRoundTrip()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("ice", "000000000000015"));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            Assert.Equal("000000000000015", json.RootElement.GetProperty("ice").GetString());
            Assert.Equal("000000000000015", (await AccountsApi.AccountAsync(_db.App(), id))!.Ice);
            using var read = await AccountsApi.GetAsync(s.Client, s.Company, id);
            using var readJson = await Api.AssertOkJsonAsync(read);
            Assert.Equal("000000000000015", readJson.RootElement.GetProperty("ice").GetString());
        }
    }

    [Theory(DisplayName = "AT-M1-04 a lower-case country is accepted and stored upper-case; EH is accepted")]
    [InlineData("ma", "MA")]
    [InlineData(" ma ", "MA")]
    [InlineData("EH", "EH")]
    [InlineData("eh", "EH")]
    [InlineData("fr", "FR")]
    [InlineData("ci", "CI")]
    public async Task CountryIsNormalisedAndAccepted(string sent, string stored)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("countryCode", sent));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            Assert.Equal(stored, json.RootElement.GetProperty("countryCode").GetString());
            Assert.Equal(stored, (await AccountsApi.AccountAsync(_db.App(), id))!.CountryCode);
        }
    }

    [Fact(DisplayName = "AT-M1-04 a two-emoji name is two code points and is accepted")]
    public async Task TwoEmojiNameIsAccepted()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(AccountsApi.Emoji + AccountsApi.Emoji));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            Assert.Equal(2, (await AccountsApi.AccountAsync(_db.App(), id))!.NameCodePoints);
        }
    }

    [Theory(DisplayName = "AT-M1-04 values at their maximum length in U+20000 code points are accepted and stored whole")]
    [InlineData("name", AccountsContract.NameMax)]
    [InlineData("code", AccountsContract.CodeMax)]
    [InlineData("phone", AccountsContract.PhoneMax)]
    [InlineData("city", AccountsContract.CityMax)]
    public async Task AstralValuesAtTheLimitAreAccepted(string member, int limit)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var value = AccountsApi.Repeat(AccountsApi.Astral, limit);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With(member, value));

        var (json, _, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            Assert.Equal(value, json.RootElement.GetProperty(member).GetString());
        }
    }

    [Theory(DisplayName = "AT-M1-04 ASCII values at their maximum length are accepted")]
    [InlineData("name", AccountsContract.NameMax)]
    [InlineData("code", AccountsContract.CodeMax)]
    [InlineData("phone", AccountsContract.PhoneMax)]
    [InlineData("city", AccountsContract.CityMax)]
    [InlineData("email", AccountsContract.EmailMax)]
    public async Task AsciiValuesAtTheLimitAreAccepted(string member, int limit)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var value = member == "email" ? LongEmail(limit) : new string('x', limit);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With(member, value));

        var (json, _, _) = await AccountsApi.AssertCreatedAsync(response);
        json.Dispose();
    }

    public static TheoryData<string, string, string?, int?> InvalidListQueries()
    {
        var data = new TheoryData<string, string, string?, int?>();
        // query, field, param, param value (field key follows from the field)
        data.Add("?pageSize=101", "pageSize", null, null);
        data.Add("?pageSize=0", "pageSize", null, null);
        data.Add("?pageSize=-1", "pageSize", null, null);
        data.Add("?page=0", "page", null, null);
        data.Add("?page=-3", "page", null, null);
        data.Add("?search=" + new string('s', AccountsContract.SearchMax + 1), "search", AccountsContract.Params.Max, AccountsContract.SearchMax);
        return data;
    }

    [Theory(DisplayName = "AT-M1-04 an invalid list query returns 400 validation-failed with the pinned field and key")]
    [MemberData(nameof(InvalidListQueries))]
    public async Task InvalidListQueryIs400(string query, string field, string? param, int? limit)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var key = field switch
        {
            "pageSize" => AccountsContract.FieldKeys.PageSize,
            "page" => AccountsContract.FieldKeys.Page,
            _ => AccountsContract.FieldKeys.MaxLength,
        };

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, query);

        using var problem = await AccountsApi.AssertValidationAsync(response, new FieldError(field, key, param, limit));
    }

    [Theory(DisplayName = "AT-M1-04 a search containing a control character returns 400 validation.invalid_characters on search, never a 500")]
    [InlineData("%00")]
    [InlineData("ab%00cd")]
    [InlineData("ab%07cd")]
    public async Task SearchWithControlCharacterIs400(string encoded)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + encoded);

        using var problem = await AccountsApi.AssertValidationAsync(response, new FieldError("search", AccountsContract.FieldKeys.InvalidCharacters));
    }

    [Fact(DisplayName = "AT-M1-04 a non-numeric pageSize returns a 400 problem")]
    public async Task NonNumericPageSizeIs400()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.ListAsync(s.Client, s.Company, "?pageSize=abc");

        using var problem = await Api.AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Theory(DisplayName = "AT-M1-04 a body of exactly 64 KB is accepted, one byte more is a malformed_body 400")]
    [InlineData(65_536, HttpStatusCode.Created)]
    [InlineData(65_537, HttpStatusCode.BadRequest)]
    public async Task BodySizeLimitIsExact(int bytes, HttpStatusCode expected)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        const string Start = "{\"name\":\"Taille\",\"extra\":\"";
        const string End = "\"}";
        var json = Start + new string('x', bytes - Start.Length - End.Length) + End;

        using var response = await AccountsApi.CreateRawAsync(s.Client, s.Company, json, AccountsApi.NewKey());

        if (expected == HttpStatusCode.Created)
        {
            (await AccountsApi.AssertCreatedAsync(response)).Body.Dispose();
        }
        else
        {
            using var problem = await Api.AssertProblemAsync(response, AccountsContract.Problems.MalformedBody);
        }
    }

    [Fact(DisplayName = "AT-M1-04 the search limit counts code points: 100 U+20000 are accepted, 101 are 400")]
    public async Task SearchLimitCountsCodePoints()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var atLimit = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString(AccountsApi.Repeat(AccountsApi.Astral, AccountsContract.SearchMax)));
        using var over = await AccountsApi.ListAsync(s.Client, s.Company, "?search=" + Uri.EscapeDataString(AccountsApi.Repeat(AccountsApi.Astral, AccountsContract.SearchMax + 1)));

        using var ok = await Api.AssertOkJsonAsync(atLimit);
        using var problem = await AccountsApi.AssertValidationAsync(
            over,
            new FieldError("search", AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.SearchMax));
    }

    public static TheoryData<string> InvalidKeys()
    {
        // The empty value is in AccountKestrelTests: TestServer drops a request header whose value is empty.
        var data = new TheoryData<string>();
        data.Add(new string('k', AccountsContract.IdempotencyKeyMax + 1));
        data.Add("cle avec espace");
        data.Add("cl\u00e9-accentu\u00e9e");
        data.Add("key\u0001control");
        data.Add("key\ttab");
        return data;
    }

    [Theory(DisplayName = "AT-M1-04 an invalid Idempotency-Key header returns 400 validation.idempotency_key on field Idempotency-Key and writes nothing")]
    [MemberData(nameof(InvalidKeys))]
    public async Task InvalidIdempotencyKeyIs400(string key)
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(), idempotencyKey: key);

        using var problem = await AccountsApi.AssertValidationAsync(
            response,
            new FieldError(AccountsContract.IdempotencyHeader, AccountsContract.FieldKeys.IdempotencyKey));
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-04 an Idempotency-Key header sent twice returns 400 validation.idempotency_key")]
    public async Task RepeatedIdempotencyKeyHeaderIs400()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var headers = new[]
        {
            AccountsApi.Header(AccountsContract.IdempotencyHeader, AccountsApi.NewKey()),
            AccountsApi.Header(AccountsContract.IdempotencyHeader, AccountsApi.NewKey())
        };

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(), headers: headers);

        using var problem = await AccountsApi.AssertValidationAsync(
            response,
            new FieldError(AccountsContract.IdempotencyHeader, AccountsContract.FieldKeys.IdempotencyKey));
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-04 an Idempotency-Key of exactly 200 visible ASCII characters is accepted")]
    public async Task IdempotencyKeyAtTheLimitIsAccepted()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var key = "!~" + new string('k', AccountsContract.IdempotencyKeyMax - 2);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(), idempotencyKey: key);

        (await AccountsApi.AssertCreatedAsync(response)).Body.Dispose();
    }

    [Fact(DisplayName = "AT-M1-04 the 404 of an unknown account id is the pinned not-found problem")]
    public async Task UnknownIdIs404()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.GetAsync(s.Client, s.Company, Guid.CreateVersion7());

        using var problem = await Api.AssertProblemAsync(response, AuthContract.Problems.NotFound);
    }

    /// <summary>A pattern-valid e-mail of exactly <paramref name="length"/> characters.</summary>
    private static string LongEmail(int length)
    {
        const string Domain = "@atlas.example";
        return new string('a', length - Domain.Length) + Domain;
    }

    [Fact(DisplayName = "AT-M1-04 the field error params are JSON numbers")]
    public async Task ParamsAreNumbers()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body(new string('n', AccountsContract.NameMax + 1)));

        using var problem = await AccountsApi.AssertValidationAsync(
            response,
            new FieldError("name", AccountsContract.FieldKeys.MaxLength, AccountsContract.Params.Max, AccountsContract.NameMax));
        var entry = problem.RootElement.GetProperty("errors").EnumerateArray().Single();
        Assert.Equal(JsonValueKind.Number, entry.GetProperty("params").GetProperty(AccountsContract.Params.Max).ValueKind);
        Assert.Equal(AccountsContract.NameMax.ToString(CultureInfo.InvariantCulture), entry.GetProperty("params").GetProperty(AccountsContract.Params.Max).GetRawText());
    }
}
