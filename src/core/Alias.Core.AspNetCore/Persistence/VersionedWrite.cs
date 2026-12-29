using Alias.Core.Companies;
using Alias.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Persistence;

/// <summary>Why a record may not be changed.</summary>
public enum VersionedRefusal
{
    /// <summary>No such record in the active company: 404, no denial, as for a read.</summary>
    NotFound,

    /// <summary>The write rule refused; the rule has written its denial: 403.</summary>
    Forbidden,

    /// <summary>The caller worked on an older version: 409 <c>stale-version</c>, no denial.</summary>
    Stale,
}

/// <summary>A tracked record that may be changed (<see cref="Record"/>), or the reason why not (<see cref="Refusal"/>).</summary>
public sealed record VersionedRecord<TEntity>(TEntity? Record, VersionedRefusal? Refusal)
    where TEntity : class;

/// <summary>
/// The update of a versioned record (CRM shared rules §6), in the order that tells a stale update from a company-scope
/// violation:
/// <list type="number">
/// <item><see cref="OpenAsync"/>: load through the company filter, then the write rule, then the version;</item>
/// <item>the caller validates and changes the record;</item>
/// <item><see cref="TrySaveAsync"/>: false when a colleague committed in between. A company-scope violation keeps its
/// exception, which <c>CompanyScopeViolationHandler</c> answers with 404 and one denial.</item>
/// </list>
/// The caller owns no transaction: <c>WithIdempotentWrite</c> rolls back every answer that is not a success.
/// </summary>
public static class VersionedWrite
{
    /// <param name="db">The context that will save the record.</param>
    /// <param name="records">Where to look, tracked and filtered by company.</param>
    /// <param name="id">The id of the route.</param>
    /// <param name="version">The version the caller read.</param>
    /// <param name="mayWrite">The write rule of the module; it writes its own denial when it refuses. Asked before the version is compared.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    public static async Task<VersionedRecord<TEntity>> OpenAsync<TEntity>(
        DbContext db,
        IQueryable<TEntity> records,
        Guid id,
        int version,
        Func<TEntity, Task<bool>> mayWrite,
        CancellationToken cancellationToken)
        where TEntity : class, ICompanyOwned, IVersioned
    {
        ArgumentNullException.ThrowIfNull(mayWrite);
        var record = await db.FindByIdAsync(records, id, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return new VersionedRecord<TEntity>(null, VersionedRefusal.NotFound);
        }

        if (!await mayWrite(record).ConfigureAwait(false))
        {
            return new VersionedRecord<TEntity>(null, VersionedRefusal.Forbidden);
        }

        return record.Version == version
            ? new VersionedRecord<TEntity>(record, null)
            : new VersionedRecord<TEntity>(null, VersionedRefusal.Stale);
    }

    /// <summary>
    /// Saves the changes. False when <paramref name="record"/> was changed by someone else after it was read: nothing is
    /// written. The question is "can this company still see the row", never the type of the exception: a row that is not
    /// visible, or a conflict on any other record of the same save, is thrown again and fails closed.
    /// </summary>
    public static async Task<bool> TrySaveAsync<TEntity>(DbContext db, TEntity record, CancellationToken cancellationToken)
        where TEntity : class, ICompanyOwned, IVersioned
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(record);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException exception)
            when (exception.Entries.Count > 0 && exception.Entries.All(entry => ReferenceEquals(entry.Entity, record)))
        {
            // Through the company filter and untracked: the tracked record would only show what this request already has.
            if (await db.FindByIdAsync(db.Set<TEntity>().AsNoTracking(), record.Id, cancellationToken).ConfigureAwait(false) is null)
            {
                throw;
            }

            return false;
        }
    }
}
