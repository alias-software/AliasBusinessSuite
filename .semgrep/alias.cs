// Semgrep rule-test fixture for .semgrep/alias.yml (not compiled; outside the .NET solution).
public sealed class RawSqlFixture
{
    public async Task Queries(AppDbContext db, string name, int id, CancellationToken cancellationToken)
    {
        // --- SQL built inline ---------------------------------------------------------------------------

        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw($"SELECT * FROM crm.accounts WHERE name = '{name}'");

        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw("SELECT * FROM crm.accounts WHERE id = " + id);

        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Database.ExecuteSqlRaw(string.Format("DELETE FROM crm.accounts WHERE id = {0}", id));

        // ruleid: alias-ef-raw-sql-built-from-strings
        await db.Database.ExecuteSqlRawAsync($"UPDATE crm.accounts SET name = '{name}'", cancellationToken);

        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Database.SqlQueryRaw<int>($"SELECT count(*) FROM crm.accounts WHERE name = '{name}'");

        // --- SQL built earlier in a variable ---------------------------------------------------------

        var interpolated = $"SELECT * FROM crm.accounts WHERE name = '{name}'";
        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw(interpolated);

        string concatenated = "DELETE FROM crm.accounts WHERE id = " + id;
        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Database.ExecuteSqlRaw(concatenated);

        var appended = "SELECT * FROM crm.accounts WHERE 1 = 1";
        appended += " AND name = '" + name + "'";
        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw(appended);

        var formatted = string.Format("SELECT id FROM crm.accounts WHERE name = '{0}'", name);
        // ruleid: alias-ef-raw-sql-built-from-strings
        db.Database.SqlQueryRaw<int>(formatted);

        // --- Safe, parameterised forms -----------------------------------------------------------------

        // ok: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSql($"SELECT * FROM crm.accounts WHERE name = {name}");

        // ok: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlInterpolated($"SELECT * FROM crm.accounts WHERE name = {name}");

        // ok: alias-ef-raw-sql-built-from-strings
        db.Database.ExecuteSql($"DELETE FROM crm.accounts WHERE id = {id}");

        // ok: alias-ef-raw-sql-built-from-strings
        db.Database.SqlQuery<int>($"SELECT count(*) FROM crm.accounts WHERE name = {name}");

        // ok: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw("SELECT * FROM crm.accounts WHERE id = {0}", id);

        const string constantSql = "SELECT * FROM crm.accounts WHERE name = {0}";
        // ok: alias-ef-raw-sql-built-from-strings
        db.Accounts.FromSqlRaw(constantSql, name);

        // ok: alias-ef-raw-sql-built-from-strings
        db.Database.SqlQueryRaw<int>("SELECT count(*) FROM crm.accounts WHERE id = {0}", id + 1);

        // --- Query filters -------------------------------------------------------------------------------

        // ruleid: alias-ignore-query-filters-outside-allow-list
        var all = db.Accounts.IgnoreQueryFilters().ToList();

        // ok: alias-ignore-query-filters-outside-allow-list
        var scoped = db.Accounts.Where(a => a.Id == id).ToList();
    }
}
