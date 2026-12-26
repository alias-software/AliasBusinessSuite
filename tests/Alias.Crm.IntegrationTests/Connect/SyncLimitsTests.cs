using System.Text.Json;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Review round 1 (T06a): future-dated changes (F2) and per-run, per-record and dead-letter bounds (F4). Real
/// PostgreSQL 18.
/// </summary>
public sealed class SyncLimitsTests
{
    private const string LimitNote = "per-run limit";

    private readonly PostgresFixture _db;

    public SyncLimitsTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-19 a change dated beyond the tolerance is dead lettered and never moves the watermark")]
    public async Task AChangeDatedBeyondTheToleranceIsDeadLetteredAndNeverMovesTheWatermark()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        var now = h.Clock.GetUtcNow();
        h.Erp.SetCustomer(MockCustomer.Create("F0001", now.AddMinutes(2), "Client fictif décalé"));
        h.Erp.SetCustomer(MockCustomer.Create("F0002", now.AddHours(1), "Client fictif futur"));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        Assert.Equal(1, run.RecordsFailed);
        Assert.Equal(13, run.RecordsCreated);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("F0002", dead.ExternalId);
        Assert.Equal("invalid:changed-at:future", dead.Reason);
        var watermark = await h.WatermarkAsync(connection);
        Assert.EndsWith("|F0001", watermark, StringComparison.Ordinal);

        // With one record per page, the second page holds only the future record: the watermark stays where it is, and
        // the record fails again on every run until its time comes (one dead letter only).
        h.Options.PageSize = 1;
        var again = await h.RunToEndAsync(connection);
        Assert.Equal("partial", again.Status);
        Assert.Equal(1, again.RecordsSkipped);
        Assert.Equal(1, again.RecordsFailed);
        Assert.EndsWith("|F0001", await h.WatermarkAsync(connection), StringComparison.Ordinal);
        Assert.Single(await h.DeadLettersAsync()); // Same record, reason and timestamp: not added again (review T06a-L3).
        Assert.Contains("already in dead letters", h.Logs.AllText, StringComparison.Ordinal);

        // Once the clock reaches it, the record is synced normally.
        h.Clock.Advance(TimeSpan.FromHours(1));
        var later = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", later.Status);
        Assert.Equal(1, later.RecordsCreated);
        Assert.EndsWith("|F0002", await h.WatermarkAsync(connection), StringComparison.Ordinal);
        Assert.Equal(14, await h.AccountCountAsync());
        Assert.Equal(14, await h.LinkCountAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a run stops at the record limit and the next runs continue without duplicates")]
    public async Task ARunStopsAtTheRecordLimitAndTheNextRunsContinueWithoutDuplicates()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.MaxRecordsPerRun = 5;

        var first = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", first.Status);
        Assert.Equal(5, first.RecordsRead);
        Assert.Contains(LimitNote, first.ErrorSummary, StringComparison.Ordinal);
        Assert.Equal("2026-11-02T08:05:00.0000000+00:00|C0005", await h.WatermarkAsync(connection));

        var second = await h.RunToEndAsync(connection);
        Assert.Equal(5, second.RecordsRead);
        Assert.Contains(LimitNote, second.ErrorSummary, StringComparison.Ordinal);

        var third = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", third.Status);
        Assert.Null(third.ErrorSummary);
        Assert.Equal(12, await h.AccountCountAsync());
        Assert.Equal(12, await h.LinkCountAsync(connection));
        Assert.Equal("2026-11-02T08:12:00.0000000+00:00|C0012", await h.WatermarkAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 the record limit never stalls on a group sharing the watermark timestamp")]
    public async Task TheRecordLimitNeverStallsOnAGroupSharingTheWatermarkTimestamp()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.MaxRecordsPerRun = 5;
        for (var i = 1; i <= 8; i++)
        {
            h.Erp.SetCustomer(MockCustomer.Create($"T{i:000}", MockErp.FixtureBase.AddMinutes(20), $"Client fictif lot {i}"));
        }

        var runs = new List<SyncRunSnapshotView>();
        for (var i = 0; i < 6; i++)
        {
            var run = await h.RunToEndAsync(connection);
            runs.Add(new SyncRunSnapshotView(run.RecordsRead, run.ErrorSummary));
            if (run.ErrorSummary is null)
            {
                break;
            }
        }

        // Runs 1–3 stop at 5 records; run 4 starts at the shared timestamp and must read the whole group (8).
        Assert.Equal([5, 5, 5, 8], runs.Select(r => r.Read));
        Assert.Null(runs[^1].Summary);
        Assert.Equal(20, await h.AccountCountAsync());
        Assert.Equal(20, await h.LinkCountAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a run stops at the duration limit and the next run resumes without duplicates")]
    public async Task ARunStopsAtTheDurationLimitAndTheNextRunResumesWithoutDuplicates()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.MaxRunDuration = TimeSpan.FromMinutes(10);
        h.Audit.OnCall = () => h.Clock.Advance(TimeSpan.FromMinutes(3));

        var first = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", first.Status);
        Assert.Equal(5, first.RecordsRead);
        Assert.Contains(LimitNote, first.ErrorSummary, StringComparison.Ordinal);

        h.Audit.OnCall = null;
        var second = await h.RunToEndAsync(connection);
        Assert.Equal("succeeded", second.Status);
        Assert.Null(second.ErrorSummary);
        Assert.Equal(12, await h.AccountCountAsync());
        Assert.Equal(12, await h.LinkCountAsync(connection));
    }

    [Fact(DisplayName = "AT-M1-19 a record with too many fields is dead lettered with a minimal payload")]
    public async Task ARecordWithTooManyFieldsIsDeadLetteredWithAMinimalPayload()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.MaxFieldsPerRecord = 10;
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
        fields.Add(MockErp.Fields.Name, "Client fictif champs");
        for (var i = 0; i < 24; i++)
        {
            fields.Add($"extra{i}", "valeur");
        }

        h.Erp.SetCustomer(new MockCustomer("W0001", MockErp.FixtureBase.AddMinutes(30), fields));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("invalid:too-many-fields", dead.Reason);
        using var payload = JsonDocument.Parse(dead.Payload!);
        Assert.True(payload.RootElement.GetProperty("truncated").GetBoolean());
        Assert.Equal(25, payload.RootElement.GetProperty("fieldCount").GetInt32());
        Assert.Equal("W0001", payload.RootElement.GetProperty("externalId").GetString());
        Assert.False(payload.RootElement.TryGetProperty("fields", out _));
    }

    [Fact(DisplayName = "AT-M1-19 an oversized dead letter payload is replaced by a minimal one")]
    public async Task AnOversizedDeadLetterPayloadIsReplacedByAMinimalOne()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        h.Options.MaxDeadLetterPayloadLength = 4096;
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
        fields.Add(MockErp.Fields.Name, "Client fictif\u0001volumineux");
        for (var i = 0; i < 10; i++)
        {
            fields.Add($"note{i}", new string('a', 900));
        }

        h.Erp.SetCustomer(new MockCustomer("V0001", MockErp.FixtureBase.AddMinutes(30), fields));

        var run = await h.RunToEndAsync(connection);

        Assert.Equal("partial", run.Status);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("invalid:control-character", dead.Reason);
        Assert.True(dead.Payload!.Length <= 4096, $"payload length {dead.Payload.Length}");
        using var payload = JsonDocument.Parse(dead.Payload);
        Assert.True(payload.RootElement.GetProperty("truncated").GetBoolean());
        Assert.Equal(11, payload.RootElement.GetProperty("fieldCount").GetInt32());
        Assert.False(payload.RootElement.TryGetProperty("fields", out _));
    }

    private sealed record SyncRunSnapshotView(int Read, string? Summary);
}
