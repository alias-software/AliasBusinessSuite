namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// AT-M1-16 negative probe of the catalog convention check. The probe table's foreign keys take ShareRowExclusive locks
/// on <c>core.companies</c> and <c>crm.accounts</c> of the shared database until the transaction ends, so it runs in the
/// non-parallel collection, never alongside the parallel tests that insert into those tables (review round 2, N-3).
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class ConventionProbeTests
{
    private readonly PostgresFixture _db;

    public ConventionProbeTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-16 convention check reports a single-column FK between company-owned tables")]
    public async Task ConventionCheckReportsSingleColumnForeignKeyBetweenCompanyOwnedTables()
    {
        // The table exists only inside this uncommitted transaction (rolled back when the connection closes).
        var violations = await Sql.ColumnAsync(
            _db.Migrator(),
            "BEGIN; " +
            "CREATE TABLE crm.convention_probe (id uuid PRIMARY KEY, company_id uuid NOT NULL REFERENCES core.companies (id), " +
            "account_id uuid CONSTRAINT fk_probe_account REFERENCES crm.accounts (id)); " +
            CompanyIsolationTests.ConventionViolationsSql);

        Assert.Contains("crm.convention_probe: FK fk_probe_account to company-owned crm.accounts does not pair company_id with company_id", violations);
        Assert.Contains("crm.convention_probe: no company_id immutability trigger", violations);
    }
}
