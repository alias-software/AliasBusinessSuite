using System.Text;
using System.Text.Json;
using Alias.Core.AspNetCore.Audit;
using Alias.Core.Audit;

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
            new AuditFieldChange("name", "Atlas Démo", "Atlas Démo SARL"),
            new AuditFieldChange("code", null, "ATL-001"),
            new AuditFieldChange("credit_limit", 10.5m, 20m),
            new AuditFieldChange("is_active", true, false),
            new AuditFieldChange("owner_id", null, id),
            new AuditFieldChange("updated_at", null, at),
            new AuditFieldChange("source", AuditFieldClassification.Plain, AuditFieldClassification.Personal),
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
            new AuditFieldChange("name", "Court-avant", "Court-apres"),
            new AuditFieldChange("notes", null, new string('n', 10_000)),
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
        var kept = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, arabic) });
        Assert.Equal(arabic, Parse(kept).GetProperty("notes").GetProperty("after").GetString());

        // jsonb prints ": " and ", ": {"a": 1, "b": [1, 2]} is 21 bytes.
        Assert.Equal(21, AuditChangesSerializer.StoredSize("""{"a":1,"b":[1,2]}"""));
        Assert.Equal(Encoding.UTF8.GetByteCount("{\"k\": \"\u0628\\n\"}"), AuditChangesSerializer.StoredSize("{\"k\":\"\\u0628\\n\"}"));
    }

    [Fact(DisplayName = "AT-M1-08 unit: the full document is kept exactly up to the cap and truncated one byte above it")]
    public void CapBoundary()
    {
        // {"notes": {"after": "<v>", "before": null}} — overhead measured, then the value sized to hit the cap exactly.
        var overhead = AuditChangesSerializer.StoredSize(AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, string.Empty) })!);
        var atCap = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, new string('x', AuditChangesSerializer.MaxBytes - overhead)) })!;
        var overCap = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("notes", null, new string('x', AuditChangesSerializer.MaxBytes - overhead + 1)) })!;

        Assert.Equal(AuditChangesSerializer.MaxBytes, AuditChangesSerializer.StoredSize(atCap));
        Assert.False(Parse(atCap).TryGetProperty("truncated", out _));
        Assert.True(Parse(overCap).GetProperty("truncated").GetBoolean());
    }

    [Fact(DisplayName = "AT-M1-08 unit: when even the field names exceed the cap, trailing names are dropped and counted")]
    public void TooManyNamesAreCounted()
    {
        var changes = Enumerable.Range(0, 1_000)
            .Select(i => new AuditFieldChange("field_with_a_long_name_" + i.ToString("D4", System.Globalization.CultureInfo.InvariantCulture), null, "v"))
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
        Assert.Throws<ArgumentException>(() => AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("name", "a", "b"), new AuditFieldChange("name", "b", "c") }));
        Assert.Throws<ArgumentException>(() => AuditChangesSerializer.Serialize(new[] { new AuditFieldChange(" ", "a", "b") }));
    }

    [Fact(DisplayName = "AT-M1-08 unit: U+0000 and unpaired surrogates are replaced so jsonb accepts the document")]
    public void UnstorableCharactersAreReplaced()
    {
        var text = AuditChangesSerializer.Serialize(new[] { new AuditFieldChange("name", "a\0b", "c\uD800d") })!;

        var json = Parse(text);
        Assert.Equal("a\uFFFDb", json.GetProperty("name").GetProperty("before").GetString());
        Assert.Equal("c\uFFFDd", json.GetProperty("name").GetProperty("after").GetString());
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
