using System.Text;
using System.Text.Json;
using Alias.Core.AspNetCore.Audit;
using Alias.Core.Audit;
using Alias.Core.Domain;

namespace Alias.Core.Tests;

/// <summary>
/// AT-M1-08 unit (T04 brief items 3 and 8, lead decisions 4 and 5): redaction and size rules of the audit <c>changes</c>
/// document, without a database. Synthetic values are built at runtime (no secret-like literal in the source).
/// </summary>
public sealed class AuditChangesSerializerTests
{
    private static readonly string[] TruncatedNames = { "name", "notes" };

    private static readonly string Hidden = string.Concat("valeur-", "cachee-", Guid.NewGuid().ToString("N")[..8]);

    [Fact(DisplayName = "AT-M1-08 unit: no changes (null or empty) serialise to null")]
    public void NoChangesIsNull()
    {
        Assert.Null(AuditChangesSerializer.Serialize(null));
        Assert.Null(AuditChangesSerializer.Serialize(Array.Empty<AuditFieldChange>()));
    }

    [Fact(DisplayName = "AT-M1-08 unit: Plain fields keep before and after, including null and typed scalar values")]
    public void PlainKeepsValues()
    {
        var id = Guid.CreateVersion7();
        var at = new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero);
        var json = Parse(AuditChangesSerializer.Serialize(new[]
        {
            new AuditFieldChange("name", "Atlas Démo", "Atlas Démo SARL", AuditFieldClassification.Plain),
            new AuditFieldChange("code", null, "ATL-001", AuditFieldClassification.Plain),
            new AuditFieldChange("credit_limit", 10.5m, 20m, AuditFieldClassification.Plain),
            new AuditFieldChange("is_active", true, false, AuditFieldClassification.Plain),
            new AuditFieldChange("owner_id", null, id, AuditFieldClassification.Plain),
            new AuditFieldChange("updated_at", null, at, AuditFieldClassification.Plain),
            new AuditFieldChange("source", AuditFieldClassification.Plain, AuditFieldClassification.Personal, AuditFieldClassification.Plain),
        }));

        Assert.Equal("Atlas Démo", json.GetProperty("name").GetProperty("before").GetString());
        Assert.Equal("Atlas Démo SARL", json.GetProperty("name").GetProperty("after").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("code").GetProperty("before").ValueKind);
        Assert.Equal(10.5m, json.GetProperty("credit_limit").GetProperty("before").GetDecimal());
        Assert.False(json.GetProperty("is_active").GetProperty("after").GetBoolean());
        Assert.Equal(id.ToString("D"), json.GetProperty("owner_id").GetProperty("after").GetString());
        Assert.Equal(at, json.GetProperty("updated_at").GetProperty("after").GetDateTimeOffset());
        Assert.Equal("Personal", json.GetProperty("source").GetProperty("after").GetString());
    }

    [Fact(DisplayName = "AT-M1-08 unit: Secret fields store [redacted] for both values and never the value")]
    public void SecretIsRedacted()
    {
        var text = AuditChangesSerializer.Serialize(new[]
        {
            new AuditFieldChange("settings_reference", Hidden + "-a", Hidden + "-b", AuditFieldClassification.Secret),
            new AuditFieldChange("cleared_reference", Hidden, null, AuditFieldClassification.Secret),
        });

        var json = Parse(text);
        AssertRedacted(json, "settings_reference");
        AssertRedacted(json, "cleared_reference");
        Assert.DoesNotContain(Hidden, text, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-08 unit: Personal fields store exactly { changed: true } without values")]
    public void PersonalStoresChangedOnly()
    {
        var text = AuditChangesSerializer.Serialize(new[]
        {
            new AuditFieldChange("email", "a@demo.alias.example", "b@demo.alias.example", AuditFieldClassification.Personal),
            new AuditFieldChange("phone", null, "+212600000003", AuditFieldClassification.Personal),
        });

        var json = Parse(text);
        foreach (var field in new[] { "email", "phone" })
        {
            var property = Assert.Single(json.GetProperty(field).EnumerateObject());
            Assert.Equal("changed", property.Name);
            Assert.Equal(JsonValueKind.True, property.Value.ValueKind);
        }

        Assert.DoesNotContain("demo.alias.example", text, StringComparison.Ordinal);
        Assert.DoesNotContain("+2126", text, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-08 unit: the secret-name safety net redacts matching names (case-insensitive substring) whatever the classification")]
    [InlineData("password", AuditFieldClassification.Plain)]
    [InlineData("UserPasswordHash", AuditFieldClassification.Plain)]
    [InlineData("client_SECRET", AuditFieldClassification.Plain)]
    [InlineData("refreshToken", AuditFieldClassification.Plain)]
    [InlineData("erp_credentials", AuditFieldClassification.Plain)]
    [InlineData("ApiKey", AuditFieldClassification.Plain)]
    [InlineData("erp_api_key", AuditFieldClassification.Plain)]
    [InlineData("DefaultConnectionString", AuditFieldClassification.Plain)]
    [InlineData("access_token", AuditFieldClassification.Personal)]
    [InlineData("db_password", AuditFieldClassification.Secret)]
    public void SafetyNetRedacts(string field, AuditFieldClassification classification)
    {
        var text = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange(field, Hidden + "-a", Hidden + "-b", classification) });

        AssertRedacted(Parse(text), field);
        Assert.DoesNotContain(Hidden, text, StringComparison.Ordinal);
        Assert.True(AuditChangesSerializer.IsSecretName(field));
    }

    [Theory(DisplayName = "AT-M1-08 unit: names without a safety-net fragment are not redacted")]
    [InlineData("name")]
    [InlineData("passport_number_type")]
    [InlineData("api")]
    [InlineData("key_account")]
    public void OtherNamesAreNotSecret(string field)
    {
        Assert.False(AuditChangesSerializer.IsSecretName(field));
    }

    [Fact(DisplayName = "AT-M1-08 unit: above 8 KB (stored jsonb text) values are dropped, names kept, truncated true, within the cap")]
    public void OversizedIsTruncated()
    {
        var text = AuditChangesSerializer.Serialize(new[]
        {
            new AuditFieldChange("name", "Court-avant", "Court-apres", AuditFieldClassification.Plain),
            new AuditFieldChange("notes", null, new string('n', 10_000), AuditFieldClassification.Plain),
        });

        Assert.NotNull(text);
        Assert.True(Encoding.UTF8.GetByteCount(text) <= AuditChangesSerializer.MaxBytes);
        Assert.True(AuditChangesSerializer.StoredSize(text) <= AuditChangesSerializer.MaxBytes);
        var json = Parse(text);
        Assert.True(json.GetProperty("truncated").GetBoolean());
        Assert.Equal(TruncatedNames, json.GetProperty("fields").EnumerateArray().Select(f => f.GetString()));
        Assert.False(json.TryGetProperty("omittedFields", out _));
        Assert.DoesNotContain("Court-", text, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-08 unit: the cap is measured on the stored jsonb text (non-ASCII counted unescaped, separators counted)")]
    public void CapUsesStoredSize()
    {
        // 2,000 Arabic letters = 4,000 UTF-8 bytes stored (12,000 bytes if escaped as \uXXXX): kept in full.
        var arabic = new string('\u0628', 2_000);
        var kept = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, arabic, AuditFieldClassification.Plain) });
        Assert.Equal(arabic, Parse(kept).GetProperty("notes").GetProperty("after").GetString());

        // jsonb prints ": " and ", ": {"a": 1, "b": [1, 2]} is 21 bytes.
        Assert.Equal(21, AuditChangesSerializer.StoredSize("""{"a":1,"b":[1,2]}"""));
        Assert.Equal(Encoding.UTF8.GetByteCount("{\"k\": \"\u0628\\n\"}"), AuditChangesSerializer.StoredSize("{\"k\":\"\\u0628\\n\"}"));
    }

    [Fact(DisplayName = "AT-M1-08 unit: the full document is kept exactly up to the cap and truncated one byte above it")]
    public void CapBoundary()
    {
        // {"notes": {"after": "<v>", "before": null}} — overhead measured, then the value sized to hit the cap exactly.
        var overhead = AuditChangesSerializer.StoredSize(AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, string.Empty, AuditFieldClassification.Plain) })!);
        var atCap = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, new string('x', AuditChangesSerializer.MaxBytes - overhead), AuditFieldClassification.Plain) })!;
        var overCap = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, new string('x', AuditChangesSerializer.MaxBytes - overhead + 1), AuditFieldClassification.Plain) })!;

        Assert.Equal(AuditChangesSerializer.MaxBytes, AuditChangesSerializer.StoredSize(atCap));
        Assert.False(Parse(atCap).TryGetProperty("truncated", out _));
        Assert.True(Parse(overCap).GetProperty("truncated").GetBoolean());
    }

    [Fact(DisplayName = "AT-M1-08 unit: when even the field names exceed the cap, trailing names are dropped and counted")]
    public void TooManyNamesAreCounted()
    {
        var changes = Enumerable.Range(0, 1_000)
            .Select(i => new AuditFieldChange("field_with_a_long_name_" + i.ToString("D4", System.Globalization.CultureInfo.InvariantCulture), null, "v", AuditFieldClassification.Plain))
            .ToArray();

        var text = AuditChangesSerializer.Serialize(changes)!;

        Assert.True(AuditChangesSerializer.StoredSize(text) <= AuditChangesSerializer.MaxBytes);
        var json = Parse(text);
        var kept = json.GetProperty("fields").GetArrayLength();
        Assert.True(kept > 0);
        Assert.Equal(changes.Length - kept, json.GetProperty("omittedFields").GetInt32());
    }

    [Fact(DisplayName = "AT-M1-08 unit: duplicate or blank field names are refused")]
    public void InvalidNamesAreRefused()
    {
        Assert.Throws<ArgumentException>(() => AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("name", "a", "b", AuditFieldClassification.Plain), new AuditFieldChange("name", "b", "c", AuditFieldClassification.Plain) }));
        Assert.Throws<ArgumentException>(() => AuditChangesSerializer.Serialize(new[] { new AuditFieldChange(" ", "a", "b", AuditFieldClassification.Plain) }));
    }

    [Fact(DisplayName = "AT-M1-08 unit: U+0000 and unpaired surrogates are replaced so jsonb accepts the document")]
    public void UnstorableCharactersAreReplaced()
    {
        var text = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("name", "a\0b", "c\uD800d", AuditFieldClassification.Plain) })!;

        var json = Parse(text);
        Assert.Equal("a\uFFFDb", json.GetProperty("name").GetProperty("before").GetString());
        Assert.Equal("c\uFFFDd", json.GetProperty("name").GetProperty("after").GetString());
    }

    [Fact(DisplayName = "AT-M1-08 unit L-1: a value outside the listed scalar types is refused (fail closed), whatever the classification")]
    public void NonScalarValuesAreRefused()
    {
        var values = new object[]
        {
            new object(),
            new[] { 1, 2 },
            new List<string> { "a" },
            new Dictionary<string, string> { { "k", "v" } },
            new Uri("https://demo.alias.example/"),
            TimeSpan.FromMinutes(5),
            new AuditFieldChange("nested", "a", "b", AuditFieldClassification.Plain),
        };

        foreach (var value in values)
        {
            foreach (var classification in Enum.GetValues<AuditFieldClassification>())
            {
                var exception = Assert.Throws<ArgumentException>(() =>
                    AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, value, classification) }));
                Assert.Contains("notes", exception.Message, StringComparison.Ordinal);
            }
        }
    }

    [Fact(DisplayName = "AT-M1-08 unit L-1: every listed scalar type is accepted")]
    public void ListedScalarsAreAccepted()
    {
        var values = new object?[]
        {
            null, "texte", true, Guid.CreateVersion7(), DateTimeOffset.UnixEpoch, DateTime.UnixEpoch, new DateOnly(2026, 12, 1),
            new TimeOnly(9, 30), AuditFieldClassification.Secret, 1.5m, 1.5d, 1.5f, 1, 1L, (short)1, (byte)1, (sbyte)1, (ushort)1,
            1u, 1ul,
        };

        var changes = values.Select((value, i) => new AuditFieldChange("f" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), null, value, AuditFieldClassification.Plain)).ToArray();

        Assert.Equal(values.Length, Parse(AuditChangesSerializer.Serialize(changes)).EnumerateObject().Count());
    }

    [Theory(DisplayName = "AT-M1-08 unit L-2: a number is measured as PostgreSQL prints numeric (fixed notation, no exponent)")]
    [InlineData("1E+300", 301)]
    [InlineData("1e300", 301)]
    [InlineData("1E-300", 302)]
    [InlineData("-1.5E-3", 7)]
    [InlineData("1.25E+2", 3)]
    [InlineData("10.50", 5)]
    [InlineData("0", 1)]
    [InlineData("-12", 3)]
    public void NumbersAreMeasuredInFixedNotation(string number, int expected)
    {
        Assert.Equal(expected, AuditChangesSerializer.StoredSize(number));
    }

    [Fact(DisplayName = "AT-M1-08 unit L-2: 20 fields of 1e300 and 1e-300 doubles and floats do not bypass the 8 KB cap")]
    public void HugeAndTinyDoublesAreCapped()
    {
        var changes = Enumerable.Range(0, 20)
            .Select(i => new AuditFieldChange("d" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), 1e300, 1e-300, AuditFieldClassification.Plain))
            .ToArray();

        var text = AuditChangesSerializer.Serialize(changes)!;

        Assert.True(AuditChangesSerializer.StoredSize(text) <= AuditChangesSerializer.MaxBytes);
        Assert.True(Parse(text).GetProperty("truncated").GetBoolean());

        // A float is measured the same way: 3e38 prints 39 digits, 1e-38 prints 40 characters.
        var single = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("f", 3e38f, 1e-38f, AuditFieldClassification.Plain) })!;
        Assert.Equal(
            AuditChangesSerializer.StoredSize("""{"f":{"before":null,"after":null}}""") - 8 + 39 + 40,
            AuditChangesSerializer.StoredSize(single));
    }

    [Theory(DisplayName = "AT-M1-08 unit F-04: the safety net matches normalised names (NFKD since P-05, lowercase, separators and format characters stripped) and the extended list")]
    [InlineData("pwd")]
    [InlineData("user_pwd")]
    [InlineData("passwd")]
    [InlineData("Passphrase")]
    [InlineData("private_key")]
    [InlineData("PrivateKey")]
    [InlineData("otp")]
    [InlineData("otp_code")]
    [InlineData("PIN")]
    [InlineData("card_pin")]
    [InlineData("pinCode")]
    [InlineData("SecurityStamp")]
    [InlineData("security_stamp")]
    [InlineData("cookie")]
    [InlineData("Authorization")]
    [InlineData("session_id")]
    [InlineData("SessionId")]
    [InlineData("api-key")]
    [InlineData("API.Key")]
    [InlineData("x_api_key")]
    [InlineData("connection_string")]
    [InlineData("Connection-String")]
    [InlineData("connstr")]
    [InlineData("ｐａｓｓｗｏｒｄ")]
    [InlineData("pass​word")]
    [InlineData("pass­word")]
    [InlineData("SECRET")]
    public void NormalisedSafetyNet(string field)
    {
        var text = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange(field, Hidden + "-a", Hidden + "-b", AuditFieldClassification.Plain) });

        Assert.True(AuditChangesSerializer.IsSecretName(field));
        Assert.DoesNotContain(Hidden, text, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-08 unit F-04: short fragments (pin, otp) match whole words only")]
    [InlineData("shipping")]
    [InlineData("mapping_id")]
    [InlineData("footprint")]
    [InlineData("opinion")]
    [InlineData("spinner")]
    public void ShortFragmentsMatchWholeWordsOnly(string field)
    {
        Assert.False(AuditChangesSerializer.IsSecretName(field));
    }

    [Theory(DisplayName = "AT-M1-08 unit F-06: a Plain field whose normalised name is personal (email, phone, mobile, tel) stores { changed: true }")]
    [InlineData("email")]
    [InlineData("E-Mail")]
    [InlineData("contact_email")]
    [InlineData("phone")]
    [InlineData("phone_2")]
    [InlineData("MobileNumber")]
    [InlineData("tel")]
    [InlineData("tel_fixe")]
    [InlineData("téléphone")]
    public void PersonalNameSafetyNet(string field)
    {
        var text = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange(field, Hidden + "-a", Hidden + "-b", AuditFieldClassification.Plain) });

        var property = Assert.Single(Parse(text).GetProperty(field).EnumerateObject());
        Assert.Equal("changed", property.Name);
        Assert.DoesNotContain(Hidden, text, StringComparison.Ordinal);
        Assert.True(AuditChangesSerializer.IsPersonalName(field));
    }

    [Theory(DisplayName = "AT-M1-08 unit F-06: names that only contain tel inside a word are not personal")]
    [InlineData("hotel_name")]
    [InlineData("satellite")]
    [InlineData("name")]
    public void TelMatchesWholeWordsOnly(string field)
    {
        Assert.False(AuditChangesSerializer.IsPersonalName(field));
    }

    [Theory(DisplayName = "AT-M1-08 unit P-05: the secret net matches NFKD names with combining marks dropped and the French terms (mdp whole token; motdepasse, jeton anywhere)")]
    [InlineData("pa\u0301ssword")]
    [InlineData("pássword")]
    [InlineData("mdp")]
    [InlineData("MDP")]
    [InlineData("nouveau_mdp")]
    [InlineData("mdpHash")]
    [InlineData("Mdp2")]
    [InlineData("motdepasse")]
    [InlineData("motDePasse")]
    [InlineData("mot_de_passe")]
    [InlineData("Mot-de-passe")]
    [InlineData("ancienMotDePasse")]
    [InlineData("jeton")]
    [InlineData("jetonAcces")]
    [InlineData("jeton_d_acces")]
    [InlineData("OTPCode")]
    public void SecretNetFrenchAndDecomposedNames(string field)
    {
        var text = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange(field, Hidden + "-a", Hidden + "-b", AuditFieldClassification.Plain) });

        Assert.True(AuditChangesSerializer.IsSecretName(field));
        Assert.DoesNotContain(Hidden, text, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-08 unit P-05: short secret terms (mdp, pin) do not match inside a token or across tokens")]
    [InlineData("cmdParser")]
    [InlineData("cmd_param")]
    [InlineData("pinned")]
    [InlineData("pinterest_url")]
    [InlineData("hairpin")]
    public void ShortSecretTermsMatchWholeTokensOnly(string field)
    {
        Assert.False(AuditChangesSerializer.IsSecretName(field));
    }

    [Theory(DisplayName = "AT-M1-08 unit P-05: the personal net matches accented and French names (tél, N° Tél, courriel, mail; gsm, fax, cin whole tokens)")]
    [InlineData("tél")]
    [InlineData("Tél.")]
    [InlineData("N° Tél")]
    [InlineData("Nº Tél")]
    [InlineData("numero_tel")]
    [InlineData("TelPortable")]
    [InlineData("courriel")]
    [InlineData("adresse_courriel")]
    [InlineData("Courriel2")]
    [InlineData("mail")]
    [InlineData("adresseMail")]
    [InlineData("mail_pro")]
    [InlineData("gsm")]
    [InlineData("GSM_2")]
    [InlineData("numeroGsm")]
    [InlineData("fax")]
    [InlineData("numFax")]
    [InlineData("cin")]
    [InlineData("CIN")]
    [InlineData("numero_cin")]
    [InlineData("CINNumber")]
    public void PersonalNetFrenchAndAccentedNames(string field)
    {
        var text = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange(field, Hidden + "-a", Hidden + "-b", AuditFieldClassification.Plain) });

        var property = Assert.Single(Parse(text).GetProperty(field).EnumerateObject());
        Assert.Equal("changed", property.Name);
        Assert.DoesNotContain(Hidden, text, StringComparison.Ordinal);
        Assert.True(AuditChangesSerializer.IsPersonalName(field));
    }

    [Theory(DisplayName = "AT-M1-08 unit P-05: short personal terms (tel, gsm, fax, cin) do not match inside a token")]
    [InlineData("hotel")]
    [InlineData("Hôtel")]
    [InlineData("hotelName")]
    [InlineData("telemetry")]
    [InlineData("television_channel")]
    [InlineData("vaccine")]
    [InlineData("vaccination_date")]
    [InlineData("cinema")]
    [InlineData("succinct")]
    [InlineData("faxed_at")]
    [InlineData("gsma_member")]
    public void ShortPersonalTermsMatchWholeTokensOnly(string field)
    {
        Assert.False(AuditChangesSerializer.IsPersonalName(field));
        Assert.False(AuditChangesSerializer.IsSecretName(field));
    }

    [Theory(DisplayName = "AT-M1-08 unit P-05: name tokens are NFKD, combining marks dropped, lowercase, split at non-alphanumerics, case changes (incl. acronym ends) and digits")]
    [InlineData("N° Tél", "n|tel")]
    [InlineData("pa\u0301ssword", "password")]
    [InlineData("CINNumber", "cin|number")]
    [InlineData("motDePasse", "mot|de|passe")]
    [InlineData("phone_2", "phone|2")]
    [InlineData("ｐａｓｓｗｏｒｄ", "password")]
    public void NameTokens(string field, string expected)
    {
        Assert.Equal(expected, string.Join('|', AuditChangesSerializer.NameWords(field)));
    }

    [Fact(DisplayName = "AT-M1-08 unit F-06: the secret safety net wins over the personal one")]
    public void SecretWinsOverPersonalName()
    {
        var text = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("email_token", Hidden + "-a", Hidden + "-b", AuditFieldClassification.Plain) });

        AssertRedacted(Parse(text), "email_token");
    }

    [Fact(DisplayName = "AT-M1-08 unit F-05: AuditFieldChange.ToString prints neither Before nor After")]
    public void FieldChangeToStringHidesValues()
    {
        var text = new AuditFieldChange("notes", Hidden + "-a", Hidden + "-b", AuditFieldClassification.Secret).ToString();

        Assert.DoesNotContain(Hidden, text, StringComparison.Ordinal);
        Assert.Contains("notes", text, StringComparison.Ordinal);
        Assert.Contains("Secret", text, StringComparison.Ordinal);
    }

    private static JsonElement Parse(string? json)
    {
        Assert.NotNull(json);
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static void AssertRedacted(JsonElement json, string field)
    {
        Assert.Equal(AuditChangesSerializer.Redacted, json.GetProperty(field).GetProperty("before").GetString());
        Assert.Equal(AuditChangesSerializer.Redacted, json.GetProperty(field).GetProperty("after").GetString());
    }
}
