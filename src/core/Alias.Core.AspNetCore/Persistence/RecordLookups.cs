using Alias.Core.Companies;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Persistence;

/// <summary>
/// The lookups of one record of a company-owned table. Use them instead of a plain equality: for a company that is missing
/// from the table's statistics PostgreSQL expects one row, so every index that starts with the company looks as cheap as the
/// right one, and it may read the whole company.
/// <para>
/// The lookups ask for the first row of a range that holds one key, in the order of that key, without a sort. Only an index
/// that gives this order can answer, and such an index is read at that key only.
/// </para>
/// <para>
/// The two constant commands below are the only raw SQL accepted in a request path (lead decision of 2026-12-27). They are not
/// a precedent.
/// </para>
/// </summary>
public static class RecordLookups
{
    /// <summary>The record with this id among <paramref name="records"/>, a query of <paramref name="db"/>, or null.</summary>
    public static Task<TEntity?> FindByIdAsync<TEntity>(
        this DbContext db,
        IQueryable<TEntity> records,
        Guid id,
        CancellationToken cancellationToken)
        where TEntity : class, ICompanyOwned
    {
        ArgumentNullException.ThrowIfNull(records);
        return FirstInIndexOrderAsync(db, records.Where(r => r.Id >= id && r.Id <= id).OrderBy(r => r.Id), cancellationToken);
    }

    /// <summary>
    /// The first row of <paramref name="ordered"/>, a query of <paramref name="db"/> restricted to a range of one key and ordered
    /// by that key, or null. For the other unique keys of a table, such as an account code.
    /// </summary>
    public static async Task<T?> FirstInIndexOrderAsync<T>(this DbContext db, IQueryable<T> ordered, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(ordered);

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
