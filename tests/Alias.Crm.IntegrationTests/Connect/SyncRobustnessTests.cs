using System.Text.Json;
using Alias.Connect.Mock;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Review round 1 (T06a): hostile or malformed ERP data must become dead letters, never a page failure that blocks the
/// watermark forever (M-1); dead-letter payloads survive key collisions (F3). Real PostgreSQL 18.
/// </summary>
public sealed class SyncRobustnessTests
{
    private readonly PostgresFixture _db;

    public SyncRobustnessTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 NUL in a name or an external id is dead lettered and the watermark advances")]
    public async Task NulInANameOrAnExternalIdIsDeadLetteredAndTheWatermarkAdvances()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.Change("C0003", MockErp.Fields.Name, "Client\0fictif", MockErp.FixtureBase.AddMinutes(3));
        h.Erp.SetCustomer(MockCustomer.Create("C\0NUL", MockErp.FixtureBase.AddMinutes(6), "Client fictif NUL"));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(2, run.RecordsFailed);
        Assert.Equal(h.Erp.Customers.Count - 2, run.RecordsCreated);
        var dead = await h.DeadLettersAsync();
        Assert.Equal(2, dead.Count);
        Assert.All(dead, d => Assert.Equal("invalid:control-character", d.Reason));
        Assert.Contains(dead, d => d.ExternalId == "C0003");
        Assert.Contains(dead, d => d.ExternalId == "C�NUL");
        Assert.All(dead, d => Assert.DoesNotContain("\\u0000", d.Payload, StringComparison.Ordinal));
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|C0012", await h.WatermarkAsync(connection));

        // The next run is not blocked by them.
        var next = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", next.Status);
    }

    [Fact(DisplayName = "AT-M1-11 credential shorter than the minimum fails the run without calling the erp or naming it")]
    public async Task CredentialShorterThanTheMinimumFailsTheRun()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.ResolvedCredentialOverride = "Qz7#k";

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("failed", run.Status);
        Assert.Contains("minimum length (8)", run.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("Qz7#k", run.ErrorSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("Qz7#k", h.Logs.AllText, StringComparison.Ordinal);
        Assert.Equal(0, h.Erp.CallCount);
    }

    [Fact(DisplayName = "AT-M1-19 dead letter payload tolerates field keys that collide after cleaning")]
    public async Task DeadLetterPayloadToleratesFieldKeysThatCollideAfterCleaning()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
        fields.Add(MockErp.Fields.Name, "Client fictif clés");
        fields.Add("k\u0001", "un");
        fields.Add("k\u0002", "deux");
        h.Erp.SetCustomer(new MockCustomer("K0001", MockErp.FixtureBase.AddMinutes(30), fields));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        var dead = Assert.Single(await h.DeadLettersAsync());
        using var payload = JsonDocument.Parse(dead.Payload!);
        var stored = payload.RootElement.GetProperty("fields");
        Assert.Equal("un", stored.GetProperty("k�").GetString());
        Assert.Equal("deux", stored.GetProperty("k�#2").GetString());
    }
}
