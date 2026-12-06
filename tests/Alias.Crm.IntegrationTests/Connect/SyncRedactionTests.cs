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
        Assert.Contains("[REDACTED]", failed.ErrorSummary, StringComparison.Ordinal);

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
}
