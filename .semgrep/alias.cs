// Semgrep rule-test fixture for .semgrep/alias.yml (not compiled; outside the .NET solution).
public sealed class RawSqlFixture
{
    private const string ClassConstSql = "SELECT * FROM crm.accounts WHERE id = {0}";

    public async Task Queries(AppDbContext db, string name, int id, string sqlParameter, CancellationToken cancellationToken)
    {
        // --- SQL built inline ---------------------------------------------------------------------------

        // ruleid: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw($"SELECT * FROM crm.accounts WHERE name = '{name}'");

        // ruleid: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw("SELECT * FROM crm.accounts WHERE id = " + id);

        // ruleid: alias-ef-raw-sql-non-literal
        db.Database.ExecuteSqlRaw(string.Format("DELETE FROM crm.accounts WHERE id = {0}", id));

        // ruleid: alias-ef-raw-sql-non-literal
        await db.Database.ExecuteSqlRawAsync($"UPDATE crm.accounts SET name = '{name}'", cancellationToken);

        // ruleid: alias-ef-raw-sql-non-literal
        db.Database.SqlQueryRaw<int>($"SELECT count(*) FROM crm.accounts WHERE name = '{name}'");

        // ruleid: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw("SELECT * FROM crm.accounts WHERE name = '@n'".Replace("@n", name));

        // --- SQL built elsewhere --------------------------------------------------------------------------

        var interpolated = $"SELECT * FROM crm.accounts WHERE name = '{name}'";
        // ruleid: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw(interpolated);

        var appended = "SELECT * FROM crm.accounts WHERE 1 = 1";
        appended += " AND name = '" + name + "'";
        // ruleid: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw(appended);

        var builder = new StringBuilder("SELECT * FROM crm.accounts WHERE name = '");
        builder.Append(name).Append('\'');
        // ruleid: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw(builder.ToString());

        // ruleid: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw(BuildSql(name));

        // ruleid: alias-ef-raw-sql-non-literal
        db.Database.ExecuteSqlRaw(sqlParameter);

        // --- Static extension-method form -----------------------------------------------------------------

        // ruleid: alias-ef-raw-sql-non-literal
        RelationalDatabaseFacadeExtensions.ExecuteSqlRaw(db.Database, sqlParameter);

        // ruleid: alias-ef-raw-sql-non-literal
        Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.FromSqlRaw(db.Accounts, sqlParameter);

        // ruleid: alias-ef-raw-sql-non-literal
        await RelationalDatabaseFacadeExtensions.ExecuteSqlRawAsync(db.Database, $"DELETE FROM crm.accounts WHERE name = '{name}'", cancellationToken);

        // ruleid: alias-ef-raw-sql-non-literal
        ExecuteSqlRaw(db.Database, sqlParameter);

        // --- Safe forms ---------------------------------------------------------------------------------

        // ok: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw("SELECT * FROM crm.accounts WHERE id = {0}", id);

        const string localConstSql = "SELECT * FROM crm.accounts WHERE name = {0}";
        // ok: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw(localConstSql, name);

        // ok: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlRaw(ClassConstSql, id);

        // ok: alias-ef-raw-sql-non-literal
        db.Database.SqlQueryRaw<int>("SELECT count(*) FROM crm.accounts WHERE id = {0}", id + 1);

        // ok: alias-ef-raw-sql-non-literal
        RelationalDatabaseFacadeExtensions.ExecuteSqlRaw(db.Database, "DELETE FROM crm.accounts WHERE id = {0}", id);

        // ok: alias-ef-raw-sql-non-literal
        db.Accounts.FromSql($"SELECT * FROM crm.accounts WHERE name = {name}");

        // ok: alias-ef-raw-sql-non-literal
        db.Accounts.FromSqlInterpolated($"SELECT * FROM crm.accounts WHERE name = {name}");

        // ok: alias-ef-raw-sql-non-literal
        db.Database.ExecuteSql($"DELETE FROM crm.accounts WHERE id = {id}");

        // ok: alias-ef-raw-sql-non-literal
        db.Database.SqlQuery<int>($"SELECT count(*) FROM crm.accounts WHERE name = {name}");

        // --- Query filters -------------------------------------------------------------------------------

        // ruleid: alias-ignore-query-filters-outside-allow-list
        var all = db.Accounts.IgnoreQueryFilters().ToList();

        // ok: alias-ignore-query-filters-outside-allow-list
        var scoped = db.Accounts.Where(a => a.Id == id).ToList();
    }

    private static string BuildSql(string name) => "SELECT * FROM crm.accounts WHERE name = '" + name + "'";
}
