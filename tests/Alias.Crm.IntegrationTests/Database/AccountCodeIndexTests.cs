using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// D-40: the application's search for a code can use the unique index. It cannot when the query leaves out the index filter or
/// compares under another collation than the column's; the answers stay right, so only the plan shows it.
/// </summary>
public sealed class AccountCodeIndexTests
{
    private readonly PostgresFixture _db;

    public AccountCodeIndexTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-10 D-40 the search for a code uses the unique index on the code key")]
    public async Task CodeSearchUsesTheIndex()
    {
        var options = (DbContextOptionsBuilder<CrmDbContext>)CrmDbContext.Configure(new DbContextOptionsBuilder<CrmDbContext>(), _db.App());
        await using var db = new CrmDbContext(options.Options);
        await db.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);

        // The table is small in tests: a full scan would be cheaper than any index.
        await db.Database.ExecuteSqlRawAsync("SET enable_seqscan = off", TestContext.Current.CancellationToken);
        await using var command = db.Accounts.WithCode(Guid.CreateVersion7(), "cli-1").CreateDbCommand();
        command.CommandText = "EXPLAIN " + command.CommandText;

        var plan = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                plan.Add(reader.GetString(0));
            }
        }

        var text = string.Join('\n', plan);
        Assert.Contains(CrmDbContext.AccountCodeIndex, text, StringComparison.Ordinal);
        Assert.Matches("Index Cond: .*code_key", text);
        TestContext.Current.TestOutputHelper?.WriteLine(command.CommandText + "\n" + text);
    }
}
