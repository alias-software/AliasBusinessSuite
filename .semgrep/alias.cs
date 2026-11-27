// Semgrep rule-test fixture for .semgrep/alias.yml (not compiled; outside the .NET solution).
public sealed class RawSqlFixture
{
    public void Queries(AppDbContext db, string name, int id)
    {
        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw($"SELECT * FROM crm.accounts WHERE name = '{name}'");

        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw("SELECT * FROM crm.accounts WHERE id = " + id);

        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Database.ExecuteSqlRaw(string.Format("DELETE FROM crm.accounts WHERE id = {0}", id));

        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Database.ExecuteSqlRawAsync($"UPDATE crm.accounts SET name = '{name}'", cancellationToken);

        // ok: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSql($"SELECT * FROM crm.accounts WHERE name = {name}");

        // ok: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw("SELECT * FROM crm.accounts WHERE id = {0}", id);

        // ruleid: alias-ignore-query-filters-outside-allow-list
        var all = db.Accounts.IgnoreQueryFilters().ToList();

        // ok: alias-ignore-query-filters-outside-allow-list
        var scoped = db.Accounts.Where(a => a.Id == id).ToList();
    }
}
