using System.Text;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// AT-M1-11 redaction (ADR-0007, threat model I2/I4): the mock credential is used (the mock ERP checks it) but never
/// appears in logs, run records, errors, dead letters or any other row of the company — even when the "ERP" echoes it in
/// error messages (raw and URL-encoded) and in record data.
/// </summary>
public sealed class SyncRedactionTests
{
    private readonly PostgresFixture _db;

    public SyncRedactionTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-11 mock credential never appears in logs run records errors or dead letters")]
    public async Task MockCredentialNeverAppearsInLogsRunRecordsErrorsOrDeadLetters()
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();

        // Run 1: one record carries the credential in its data → dead letter (never stored in CRM), run partial.
        h.Erp.Faults.LeakCredentialInto.Add("C0006");
        var partial = await h.RunToEndAsync(connection);
        Assert.Equal("partial", partial.Status);
        var dead = Assert.Single(await h.DeadLettersAsync());
        Assert.Equal("C0006", dead.ExternalId);
        Assert.Equal("credential-in-record", dead.Reason);
        Assert.Contains("[REDACTED]", dead.Payload, StringComparison.Ordinal);

        // Run 2: the ERP keeps failing with an error that echoes the credential (URL-encoded) → failed after retries.
        h.Erp.Faults.UnavailableFromCall = h.Erp.CallCount + 1;
        var failed = await h.RunToEndAsync(connection);
        Assert.Equal("failed", failed.Status);
        Assert.Equal("erp-call-failed: ERP call failed after 3 attempt(s) (transient error).", failed.ErrorSummary);
        Assert.Contains(h.Logs.Entries, e => e.Contains("ConnectRunFailed", StringComparison.Ordinal) && e.Contains("[REDACTED]", StringComparison.Ordinal));

        // Non-vacuous: the credential was really used, and the failures were really logged.
        Assert.Equal(h.Erp.Customers.Count - 1, await h.AccountCountAsync());
        Assert.Contains(h.Logs.Entries, e => e.Contains("ConnectCallRetry", StringComparison.Ordinal));
        Assert.Contains(h.Logs.Entries, e => e.Contains("ConnectRunFailed", StringComparison.Ordinal));
        Assert.Contains(h.Logs.Entries, e => e.Contains("ConnectRecordDeadLettered", StringComparison.Ordinal));

        var encoded = Uri.EscapeDataString(h.Credential);
        foreach (var form in new[] { h.Credential, encoded })
        {
            Assert.DoesNotContain(form, h.Logs.AllText, StringComparison.Ordinal);
            Assert.DoesNotContain(form, failed.ErrorSummary, StringComparison.Ordinal);
            Assert.DoesNotContain(form, dead.Reason, StringComparison.Ordinal);
            Assert.DoesNotContain(form, dead.Payload, StringComparison.Ordinal);
            Assert.DoesNotContain(form, await h.DumpCompanyRowsAsync(), StringComparison.Ordinal);
        }
    }

    [Theory(DisplayName = "AT-M1-11 a credential in the external id of the last record of a page never reaches the watermark")]
    [InlineData("raw")]
    [InlineData("url")]
    [InlineData("base64")]
    public async Task ACredentialInTheLastExternalIdOfAPageNeverReachesTheWatermark(string form)
    {
        await using var h = await ConnectHarness.CreateAsync(_db);
        var connection = await h.ConnectionAsync();
        string[] forms = [h.Credential, Uri.EscapeDataString(h.Credential), Convert.ToBase64String(Encoding.UTF8.GetBytes(h.Credential))];
        var leaked = forms[form switch { "raw" => 0, "url" => 1, _ => 2 }];
        // Sorts right after C0004 at 08:04: the last record of the first page (page size 5) — review round 3, S-1.
        h.Erp.SetCustomer(MockCustomer.Create("C0004" + leaked, MockErp.FixtureBase.AddMinutes(4), "Client fictif écho"));
        h.Options.MaxRecordsPerRun = 5; // the run stops after page 1, so page 1's watermark is the one stored

        var first = await h.RunToEndAsync(connection);

        Assert.Equal("partial", first.Status);
        Assert.Equal(5, first.RecordsRead);
        // Rejected record last in the page: timestamp only (the id suffix is diagnostic; resume reads the timestamp).
        Assert.Equal("2026-11-02T08:04:00.0000000+00:00", await h.WatermarkAsync(connection));

        h.Options.MaxRecordsPerRun = 10_000;
        var rest = await h.RunToEndAsync(connection);
        Assert.Equal("partial", rest.Status);
        Assert.Equal(12, await h.AccountCountAsync());

        // The redacted id differs from the raw one, so the overlap re-read adds a second dead letter (round 3, S-2 rule).
        var dead = await h.DeadLettersAsync();
        Assert.Equal(2, dead.Count);
        Assert.All(dead, d => Assert.Equal("C0004[REDACTED]", d.ExternalId));
        Assert.All(dead, d => Assert.Equal("credential-in-record", d.Reason));

        var rows = await h.DumpCompanyRowsAsync();
        foreach (var f in forms)
        {
            Assert.DoesNotContain(f, rows, StringComparison.Ordinal);
            Assert.DoesNotContain(f, h.Logs.AllText, StringComparison.Ordinal);
            Assert.All(dead, d => Assert.DoesNotContain(f, d.Payload, StringComparison.Ordinal));
        }
    }
}
