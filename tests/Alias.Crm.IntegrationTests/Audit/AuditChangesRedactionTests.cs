using System.Text;
using System.Text.Json;
using Alias.Core.Audit;
using Alias.Core.Domain;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>
/// AT-M1-08 (T04 items 3 and 8, ADR-0006, T06a security F7): the audit service redacts <c>changes</c> before they reach the
/// row — secrets never stored, the interim personal-data rule (email and phone only as <c>{ "changed": true }</c>; legal
/// entity fields in clear), the name-based safety net, and the 8 KB cap. Asserted on the stored row (administrator read).
/// </summary>
public sealed class AuditChangesRedactionTests
{
    private readonly PostgresFixture _db;

    public AuditChangesRedactionTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-08 Plain field changes, including the legal-entity fields of the interim rule, are stored in clear as before and after")]
    public async Task PlainFieldsAreStoredInClear()
    {
        var changes = await StoredChangesAsync(
            new AuditFieldChange("name", "Atlas Démo", "Atlas Démo SARL", AuditFieldClassification.Plain),
            new AuditFieldChange("code", null, "ATL-001", AuditFieldClassification.Plain),
            new AuditFieldChange("ice", "001234567000089", "001234567000090", AuditFieldClassification.Plain),
            new AuditFieldChange("city", "Rabat", "Casablanca", AuditFieldClassification.Plain),
            new AuditFieldChange("country_code", "MA", "FR", AuditFieldClassification.Plain),
            new AuditFieldChange("source", "manual", "erp", AuditFieldClassification.Plain));

        var json = AuditData.ParseObject(changes);
        AssertClear(json, "name", "Atlas Démo", "Atlas Démo SARL");
        AssertClear(json, "code", null, "ATL-001");
        AssertClear(json, "ice", "001234567000089", "001234567000090");
        AssertClear(json, "city", "Rabat", "Casablanca");
        AssertClear(json, "country_code", "MA", "FR");
        AssertClear(json, "source", "manual", "erp");
        Assert.False(json.TryGetProperty("truncated", out _), "a small change set must not be truncated");
    }

    [Fact(DisplayName = "AT-M1-08 interim personal-data rule: Personal fields (email, phone) are stored as changed true without values")]
    public async Task PersonalFieldsAreStoredWithoutValues()
    {
        var changes = await StoredChangesAsync(
            new AuditFieldChange("email", "ancien.contact@demo.alias.example", "nouveau.contact@demo.alias.example", AuditFieldClassification.Personal),
            new AuditFieldChange("phone", "+212600000001", "+212600000002", AuditFieldClassification.Personal),
            new AuditFieldChange("name", "Oasis Démo", "Oasis Démo SA", AuditFieldClassification.Plain));

        var json = AuditData.ParseObject(changes);
        foreach (var field in new[] { "email", "phone" })
        {
            var value = json.GetProperty(field);
            Assert.Equal(JsonValueKind.Object, value.ValueKind);
            var property = Assert.Single(value.EnumerateObject());
            Assert.Equal("changed", property.Name);
            Assert.Equal(JsonValueKind.True, property.Value.ValueKind);
        }

        Assert.DoesNotContain("contact@demo.alias.example", changes, StringComparison.Ordinal);
        Assert.DoesNotContain("+2126000000", changes, StringComparison.Ordinal);
        AssertClear(json, "name", "Oasis Démo", "Oasis Démo SA");
    }

    [Fact(DisplayName = "AT-M1-08 Secret fields are stored as [redacted] and the value never reaches the row")]
    public async Task SecretFieldsAreRedacted()
    {
        // Values built at runtime (synthetic) so that no secret-like literal sits in the source.
        var marker = string.Concat("valeur-", "cachee-", Guid.NewGuid().ToString("N")[..8]);
        var changes = await StoredChangesAsync(
            new AuditFieldChange("settings_reference", marker + "-avant", marker + "-apres", AuditFieldClassification.Secret));

        var json = AuditData.ParseObject(changes);
        AssertRedacted(json, "settings_reference");
        Assert.DoesNotContain(marker, changes, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-08 a field whose name matches the secret safety net is redacted whatever its classification")]
    [InlineData("password", AuditFieldClassification.Plain)]
    [InlineData("PasswordHash", AuditFieldClassification.Plain)]
    [InlineData("clientSecret", AuditFieldClassification.Plain)]
    [InlineData("refresh_token", AuditFieldClassification.Plain)]
    [InlineData("Credential", AuditFieldClassification.Plain)]
    [InlineData("ApiKey", AuditFieldClassification.Plain)]
    [InlineData("erp_api_key", AuditFieldClassification.Plain)]
    [InlineData("ConnectionString", AuditFieldClassification.Plain)]
    [InlineData("access_token", AuditFieldClassification.Personal)]
    [InlineData("DB_PASSWORD", AuditFieldClassification.Personal)]
    public async Task SafetyNetRedactsMatchingFieldNames(string field, AuditFieldClassification classification)
    {
        var changes = await StoredChangesAsync(
            new AuditFieldChange(field, "fuite-avant-" + field, "fuite-apres-" + field, classification));

        var json = AuditData.ParseObject(changes);
        AssertRedacted(json, field);
        Assert.DoesNotContain("fuite-", changes, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-08 changes above 8 KB keep only the field names, with truncated true, and stay within the cap")]
    public async Task OversizedChangesAreTruncated()
    {
        var changes = await StoredChangesAsync(
            new AuditFieldChange("name", "ValeurCourteAvantT04", "ValeurCourteApresT04", AuditFieldClassification.Plain),
            new AuditFieldChange("notes", null, new string('n', 10_000), AuditFieldClassification.Plain));

        Assert.NotNull(changes);
        Assert.True(
            Encoding.UTF8.GetByteCount(changes) <= AuditContract.MaxChangesBytes,
            $"stored changes are {Encoding.UTF8.GetByteCount(changes)} bytes, cap {AuditContract.MaxChangesBytes}");
        var json = AuditData.ParseObject(changes);
        Assert.True(json.TryGetProperty("truncated", out var truncated) && truncated.ValueKind == JsonValueKind.True, $"no truncated: true in {changes}");
        Assert.Contains("name", changes, StringComparison.Ordinal);
        Assert.Contains("notes", changes, StringComparison.Ordinal);
        Assert.DoesNotContain("ValeurCourte", changes, StringComparison.Ordinal);
        Assert.DoesNotContain("nnnnnnnnnn", changes, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-08 changes below 8 KB are stored in full")]
    public async Task ChangesBelowTheCapAreKept()
    {
        var notes = new string('k', 6_000);
        var changes = await StoredChangesAsync(new AuditFieldChange("notes", null, notes, AuditFieldClassification.Plain));

        var json = AuditData.ParseObject(changes);
        AssertClear(json, "notes", null, notes);
        Assert.False(json.TryGetProperty("truncated", out _));
    }

    [Fact(DisplayName = "AT-M1-08 L-2 doubles of 1e300 and 1e-300 in 20 fields do not bypass the cap: octet_length(changes::text) <= 8192")]
    public async Task HugeAndTinyDoublesStayWithinTheCap()
    {
        var objectId = "t04-doubles-" + Guid.CreateVersion7().ToString("N");
        var fields = Enumerable.Range(0, 20)
            .Select(i => new AuditFieldChange("ratio_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), 1e300, 1e-300, AuditFieldClassification.Plain))
            .ToArray();

        await AppendAsync(objectId, fields);

        var stored = await Sql.ScalarAsync<int>(
            _db.Admin(),
            "SELECT octet_length(changes::text) FROM core.audit_events WHERE object_id = @object",
            ("object", objectId));
        Assert.True(stored <= AuditContract.MaxChangesBytes, $"stored changes are {stored} bytes, cap {AuditContract.MaxChangesBytes}");
        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: objectId));
        Assert.True(AuditData.ParseObject(row.Changes).GetProperty("truncated").GetBoolean());
    }

    [Fact(DisplayName = "AT-M1-08 F-04 / F-06 a Plain field named like a secret (normalised) is redacted, one named like personal data stores changed true")]
    public async Task NormalisedNameSafetyNets()
    {
        var marker = string.Concat("valeur-", "nommee-", Guid.NewGuid().ToString("N")[..8]);
        var changes = await StoredChangesAsync(
            new AuditFieldChange("User-PWD", marker + "-a", marker + "-b", AuditFieldClassification.Plain),
            new AuditFieldChange("contact_email", marker + "-c", marker + "-d", AuditFieldClassification.Plain),
            new AuditFieldChange("Mobile.Number", marker + "-e", marker + "-f", AuditFieldClassification.Plain));

        var json = AuditData.ParseObject(changes);
        AssertRedacted(json, "User-PWD");
        foreach (var field in new[] { "contact_email", "Mobile.Number" })
        {
            var property = Assert.Single(json.GetProperty(field).EnumerateObject());
            Assert.Equal("changed", property.Name);
        }

        Assert.DoesNotContain(marker, changes, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-08 an entry without changes stores SQL NULL in changes")]
    public async Task NoChangesStoresNull()
    {
        var objectId = "t04-nochanges-" + Guid.CreateVersion7().ToString("N");
        await AppendAsync(objectId, changes: null);

        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: objectId));
        Assert.Null(row.Changes);
    }

    private async Task<string?> StoredChangesAsync(params AuditFieldChange[] changes)
    {
        var objectId = "t04-changes-" + Guid.CreateVersion7().ToString("N");
        await AppendAsync(objectId, changes);
        var row = Assert.Single(await AuditData.RowsAsync(_db.Admin(), objectId: objectId));
        return row.Changes;
    }

    private async Task AppendAsync(string objectId, IReadOnlyList<AuditFieldChange>? changes)
    {
        var company = await TestData.CompanyAsync(_db.App());
        await using var host = new CrmHost(_db.App());
        using var scope = AuditData.Scope(host, company);
        var audit = scope.ServiceProvider.GetRequiredService<IAuditWriter>();
        await audit.AppendAsync(
            new AuditEntry(
                "t04.test.changed",
                AuditOutcomes.Success,
                Guid.CreateVersion7(),
                "t04.redaction@demo.alias.example",
                company,
                "test",
                objectId,
                Changes: changes),
            TestContext.Current.CancellationToken);
    }

    private static void AssertClear(JsonElement changes, string field, string? before, string? after)
    {
        Assert.True(changes.TryGetProperty(field, out var value), $"field {field} missing");
        Assert.Equal(before, StringOrNull(value.GetProperty("before")));
        Assert.Equal(after, StringOrNull(value.GetProperty("after")));
    }

    private static void AssertRedacted(JsonElement changes, string field)
    {
        Assert.True(changes.TryGetProperty(field, out var value), $"field {field} missing");
        Assert.Equal(AuditContract.Redacted, value.GetProperty("before").GetString());
        Assert.Equal(AuditContract.Redacted, value.GetProperty("after").GetString());
    }

    private static string? StringOrNull(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.GetString();
}
