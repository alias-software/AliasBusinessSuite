using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Review round 3 (T06a S-2, L-2, S-4): a record already in dead letters is not added again only when the stored id is
/// the raw id (nothing changed by cleaning, redaction or truncation) and the whole payload is the same. Real PostgreSQL 18.
/// </summary>
public sealed class SyncDeadLetterDedupeTests
{
    private readonly PostgresFixture _db;

    public SyncDeadLetterDedupeTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 two distinct raw ids that clean to the same value both get dead letters")]
    public async Task TwoDistinctRawIdsThatCleanToTheSameValueBothGetDeadLetters()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        // Same reason, change timestamp and fields; both ids clean to "D\uFFFD".
        h.Erp.SetCustomer(MockCustomer.Create("D\u0001", MockErp.FixtureBase.AddMinutes(13), "Client fictif double"));
        h.Erp.SetCustomer(MockCustomer.Create("D\u0002", MockErp.FixtureBase.AddMinutes(13), "Client fictif double"));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(2, run.RecordsFailed);
        var dead = await h.DeadLettersAsync();
        Assert.Equal(["D\uFFFD", "D\uFFFD"], dead.Select(d => d.ExternalId));
        Assert.All(dead, d => Assert.Equal("invalid:control-character", d.Reason));
        Assert.Equal("2 record(s) failed: 2 sent to dead letters, 0 already there.", run.ErrorSummary);
    }

    [Fact(DisplayName = "AT-M1-19 the same rejected record read again by a later run is dead lettered once")]
    public async Task TheSameRejectedRecordReadAgainIsDeadLetteredOnce()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        // Last overall: every later run re-reads it (overlap at the watermark timestamp).
        h.Erp.SetCustomer(MockCustomer.Create("V0001", MockErp.FixtureBase.AddMinutes(13), "Client fictif courriel", email: "pas-un-courriel"));

        var first = await h.RunToEndAsync(connection);
        var second = await h.RunToEndAsync(connection);

        Assert.Equal("partial", first.Status);
        Assert.Equal("1 record(s) failed: 1 sent to dead letters, 0 already there.", first.ErrorSummary);
        Assert.Equal(1, second.RecordsRead);
        Assert.Equal(1, second.RecordsFailed);
        Assert.Equal("1 record(s) failed: 0 sent to dead letters, 1 already there.", second.ErrorSummary);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("V0001", dead.ExternalId);
        Assert.Equal("invalid:email:format", dead.Reason);
        Assert.Contains(h.Logs.Entries, e => e.Contains("ConnectRecordDeadLetterKnown", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "AT-M1-19 a rejected record whose payload changed without a new change timestamp gets a new dead letter")]
    public async Task ARejectedRecordWhosePayloadChangedGetsANewDeadLetter()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var at = MockErp.FixtureBase.AddMinutes(13);
        h.Erp.SetCustomer(MockCustomer.Create("V0002", at, "Client fictif courriel", email: "pas-un-courriel"));
        await h.RunToEndAsync(connection);

        // Same id, reason and change timestamp, different data (an ERP that does not move its change timestamp).
        h.Erp.SetCustomer(MockCustomer.Create("V0002", at, "Client fictif courriel", email: "toujours-pas-un-courriel"));
        await h.RunToEndAsync(connection);

        var dead = await h.DeadLettersAsync();
        Assert.Equal(2, dead.Count);
        Assert.Contains("toujours-pas-un-courriel", dead[1].Payload, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-19 a record with an empty external id is dead lettered once across two runs")]
    public async Task ARecordWithAnEmptyExternalIdIsDeadLetteredOnceAcrossTwoRuns()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Erp.SetCustomer(MockCustomer.Create(string.Empty, MockErp.FixtureBase.AddMinutes(13), "Client fictif sans id"));

        var first = await h.RunToEndAsync(connection);
        var second = await h.RunToEndAsync(connection);

        Assert.Equal("partial", first.Status);
        Assert.Equal(1, second.RecordsRead);
        Assert.Equal(1, second.RecordsFailed);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Null(dead.ExternalId);
        Assert.Equal("invalid:external-id", dead.Reason);
        Assert.Equal("2026-11-02T08:13:00.0000000+00:00", await h.WatermarkAsync(connection));
    }
}
