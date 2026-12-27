using Alias.Crm.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Alias.Crm.Persistence;

/// <summary>
/// The lookups of one account by code or by id. Use them instead of a plain equality: for a company that is missing from the
/// table's statistics PostgreSQL expects one account, so every index that starts with the company looks as cheap as the right
/// one, and it may read the whole company.
/// <para>
/// The lookups ask for the first row of a range that holds one key, in the order of that key, without a sort. Only an index
/// that gives this order can answer, and such an index is read at that key only.
/// </para>
/// </summary>
internal static class AccountLookups
{
    /// <summary>The id of the company's account that has this code (D-40), or null.</summary>
    public static Task<Guid?> FindIdByCodeAsync(this CrmDbContext db, Guid companyId, string code, CancellationToken cancellationToken) =>
        FirstWithoutSortAsync(db, db.Accounts.WithCode(companyId, code).Select(a => (Guid?)a.Id), cancellationToken);

    /// <summary>The account with this id among <paramref name="accounts"/>, a query of <paramref name="db"/>, or null.</summary>
    public static Task<Account?> FindByIdAsync(
        this CrmDbContext db,
        IQueryable<Account> accounts,
        Guid id,
        CancellationToken cancellationToken) =>
        FirstWithoutSortAsync(db, accounts.Where(a => a.Id >= id && a.Id <= id).OrderBy(a => a.Id), cancellationToken);

    private static async Task<T?> FirstWithoutSortAsync<T>(CrmDbContext db, IQueryable<T> ordered, CancellationToken cancellationToken)
    {
        // The setting belongs to the session: the three commands need the same connection.
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await db.Database.ExecuteSqlRawAsync("SET enable_sort = off", cancellationToken).ConfigureAwait(false);
            var first = await ordered.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

            // Not in a finally block: after an error, the rollback of the transaction or the return to the pool restores it.
            await db.Database.ExecuteSqlRawAsync("RESET enable_sort", cancellationToken).ConfigureAwait(false);
            return first;
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }
}
