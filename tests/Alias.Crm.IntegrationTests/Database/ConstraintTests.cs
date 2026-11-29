namespace Alias.Crm.IntegrationTests.Database;

/// <summary>Database constraints behind AT-M1-04 (ICE), AT-M1-10 (code per company) and AT-M1-19 (sync safety).</summary>
public sealed class ConstraintTests
{
    private const string InsertAccount = """
        INSERT INTO crm.accounts (id, company_id, name, ice, source, created_at, updated_at)
        VALUES (@id, @company, 'Client ICE', @ice, 'manual', now(), now())
        """;

    private const string InsertRunningRun = """
        INSERT INTO connect.sync_runs (id, company_id, connection_id, object_type, status, started_at, lease_expires_at,
            records_read, records_created, records_updated, records_skipped, records_failed)
        VALUES (@id, @company, @connection, 'customers', 'running', now(), now() + interval '5 minutes', 0, 0, 0, 0, 0)
        """;

    private readonly PostgresFixture _db;

    public ConstraintTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-04 ice check accepts exactly 15 digits or null")]
    [InlineData("001234567890123")]
    [InlineData("000000000000000")]
    [InlineData(null)]
    public async Task IceCheckAcceptsExactly15DigitsOrNull(string? ice)
    {
        var company = await TestData.CompanyAsync(_db.App());
        var id = Guid.CreateVersion7();

        Assert.Equal(1, await Sql.ExecAsync(_db.App(), InsertAccount, ("id", id), ("company", company), ("ice", ice)));
        Assert.Equal(ice, await Sql.ScalarAsync<string>(_db.App(), "SELECT ice FROM crm.accounts WHERE id = @id", ("id", id)));
    }

    [Theory(DisplayName = "AT-M1-04 ice check rejects anything else")]
    [InlineData("12345678901234")]
    [InlineData("1234567890123456")]
    [InlineData("12345678901234A")]
    [InlineData(" 12345678901234")]
    [InlineData("")]
    public async Task IceCheckRejectsAnythingElse(string ice)
    {
        var company = await TestData.CompanyAsync(_db.App());

        var exception = await Sql.FailsWithAsync(Sql.CheckViolation, () =>
            Sql.ExecAsync(_db.App(), InsertAccount, ("id", Guid.CreateVersion7()), ("company", company), ("ice", ice)));
        Assert.Equal("ck_accounts_ice_format", exception.ConstraintName);
    }

    [Fact(DisplayName = "AT-M1-04 account defaults to morocco and rejects invalid name and country")]
    public async Task AccountDefaultsToMoroccoAndRejectsInvalidNameAndCountry()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var id = await TestData.AccountAsync(_db.App(), company);
        Assert.Equal("MA", await Sql.ScalarAsync<string>(_db.App(), "SELECT country_code FROM crm.accounts WHERE id = @id", ("id", id)));

        await Sql.FailsWithAsync(Sql.CheckViolation, () => Sql.ExecAsync(
            _db.App(),
            "INSERT INTO crm.accounts (id, company_id, name, source, created_at, updated_at) VALUES (@id, @c, 'X', 'manual', now(), now())",
            ("id", Guid.CreateVersion7()),
            ("c", company)));
        await Sql.FailsWithAsync(Sql.CheckViolation, () => Sql.ExecAsync(
            _db.App(),
            "INSERT INTO crm.accounts (id, company_id, name, country_code, source, created_at, updated_at) VALUES (@id, @c, 'Client', 'ma', 'manual', now(), now())",
            ("id", Guid.CreateVersion7()),
            ("c", company)));
        await Sql.FailsWithAsync(Sql.CheckViolation, () => Sql.ExecAsync(
            _db.App(),
            "INSERT INTO crm.accounts (id, company_id, name, source, created_at, updated_at) VALUES (@id, @c, 'Client', 'import', now(), now())",
            ("id", Guid.CreateVersion7()),
            ("c", company)));
    }

    [Fact(DisplayName = "AT-M1-10 account code is unique per company only")]
    public async Task AccountCodeIsUniquePerCompanyOnly()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        await TestData.AccountAsync(_db.App(), companyA, "CLI-001");

        var exception = await Sql.FailsWithAsync(Sql.UniqueViolation, () => TestData.AccountAsync(_db.App(), companyA, "CLI-001"));
        Assert.Equal("ux_accounts_company_id_code", exception.ConstraintName);

        await TestData.AccountAsync(_db.App(), companyB, "CLI-001");
        await TestData.AccountAsync(_db.App(), companyA, null);
        await TestData.AccountAsync(_db.App(), companyA, null);
    }

    [Fact(DisplayName = "AT-M1-19 at most one running sync run per connection and object type")]
    public async Task AtMostOneRunningSyncRunPerConnectionAndObjectType()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var connection = await TestData.ConnectionAsync(_db.App(), company);
        var first = Guid.CreateVersion7();
        await Sql.ExecAsync(_db.App(), InsertRunningRun, ("id", first), ("company", company), ("connection", connection));

        var exception = await Sql.FailsWithAsync(Sql.UniqueViolation, () =>
            Sql.ExecAsync(_db.App(), InsertRunningRun, ("id", Guid.CreateVersion7()), ("company", company), ("connection", connection)));
        Assert.Equal("ux_sync_runs_one_running_per_connection_object", exception.ConstraintName);

        // A running run needs a lease; finishing requires finished_at.
        await Sql.FailsWithAsync(Sql.CheckViolation, () => Sql.ExecAsync(
            _db.App(), "UPDATE connect.sync_runs SET status = 'succeeded' WHERE id = @id", ("id", first)));
        await Sql.ExecAsync(
            _db.App(),
            "UPDATE connect.sync_runs SET status = 'interrupted', finished_at = now(), lease_expires_at = NULL WHERE id = @id",
            ("id", first));

        Assert.Equal(1, await Sql.ExecAsync(
            _db.App(), InsertRunningRun, ("id", Guid.CreateVersion7()), ("company", company), ("connection", connection)));
    }

    [Fact(DisplayName = "AT-M1-19 external id is unique per connection not across connections")]
    public async Task ExternalIdIsUniquePerConnectionNotAcrossConnections()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var test = await TestData.ConnectionAsync(_db.App(), company);
        var prod = await TestData.ConnectionAsync(_db.App(), company);
        const string InsertLink = """
            INSERT INTO connect.external_links (id, company_id, connection_id, object_type, external_id, alias_object_id, created_at, updated_at)
            VALUES (@id, @company, @connection, 'customers', 'C0001', @object, now(), now())
            """;

        await Sql.ExecAsync(_db.App(), InsertLink, ("id", Guid.CreateVersion7()), ("company", company), ("connection", test), ("object", Guid.CreateVersion7()));
        await Sql.ExecAsync(_db.App(), InsertLink, ("id", Guid.CreateVersion7()), ("company", company), ("connection", prod), ("object", Guid.CreateVersion7()));

        var exception = await Sql.FailsWithAsync(Sql.UniqueViolation, () => Sql.ExecAsync(
            _db.App(), InsertLink, ("id", Guid.CreateVersion7()), ("company", company), ("connection", test), ("object", Guid.CreateVersion7())));
        Assert.Equal("ux_external_links_company_connection_object_external_id", exception.ConstraintName);
    }
}
