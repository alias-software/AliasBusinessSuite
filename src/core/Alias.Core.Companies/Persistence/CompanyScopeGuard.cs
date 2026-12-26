using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Alias.Core.Companies.Persistence;

/// <summary>
/// SaveChanges company guard (ADR-0004 §3, T04 brief item 6), installed on every context built from host options by
/// <see cref="CompanyScopeDbContextOptionsExtensions.UseCompanyScope"/>. Before any SQL is sent it throws
/// <see cref="CompanyScopeViolationException"/> when a tracked <see cref="ICompanyOwned"/> entity:
/// <list type="number">
/// <item>has a modified <c>CompanyId</c> — checked on the original and current values <b>before</b> change detection, so
/// the guard answers before EF's own key-change exception (<c>CompanyId</c> is part of the alternate key
/// <c>(company_id, id)</c>);</item>
/// <item>is Added, Modified or Deleted while there is no company scope (fail closed);</item>
/// <item>is Added, Modified or Deleted with <c>CompanyId</c> = <see cref="Guid.Empty"/> or another company than the scope.</item>
/// </list>
/// The guard never assigns <c>CompanyId</c>: services set it from the company context. Stateless (one shared instance);
/// the scope is read from the context's <see cref="CompanyScopeOptionsExtension"/>. Not covered (documented): bulk
/// <c>ExecuteUpdate</c>/<c>ExecuteDelete</c> and raw SQL bypass SaveChanges (the query filters still apply to bulk
/// operations); the database keeps its own guards (composite foreign keys, <c>company_id</c> immutability trigger).
/// <para>
/// Known limit (code review round 2 L-3): rule 1 relies on change detection not having run yet. When a caller modifies
/// <c>CompanyId</c> and then calls <c>ChangeTracker.DetectChanges()</c> (or anything that triggers it, such as
/// <c>Entry(...).State</c> reads or <c>HasChanges()</c>) before <c>SaveChanges</c>, EF throws its own
/// <see cref="InvalidOperationException"/> for the modified alternate key first. That still fails closed (nothing is
/// written), but the request ends as a 500 and no <c>core.company.scope_violation</c> row is written.
/// </para>
/// <para>
/// <c>CompanyId</c> is also a concurrency token (<c>IsCompanyOwned</c>, security review round 2 F-01): an UPDATE or DELETE
/// is sent as <c>WHERE id = @id AND company_id = @original</c>, so a stub entity carrying the active company and another
/// company's id affects no row and EF throws <see cref="DbUpdateConcurrencyException"/>, which the host maps to the same
/// 404 and denial as this guard.
/// </para>
/// </summary>
public sealed class CompanyScopeGuard : SaveChangesInterceptor
{
    private CompanyScopeGuard()
    {
    }

    public static CompanyScopeGuard Instance { get; } = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Check(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Check(eventData.Context);
        return ValueTask.FromResult(result);
    }

    /// <summary>Applies the rules to every tracked company-owned entry of <paramref name="context"/>.</summary>
    public static void Check(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var companyId = CompanyScopeOptionsExtension.ScopeOf(context.GetService<IDbContextOptions>())?.CompanyId;
        var tracker = context.ChangeTracker;
        var autoDetect = tracker.AutoDetectChangesEnabled;
        tracker.AutoDetectChangesEnabled = false;
        try
        {
            // 1. Before change detection: a changed CompanyId (EF would otherwise throw its own key-change exception).
            foreach (var entry in tracker.Entries<ICompanyOwned>())
            {
                if (entry.State is EntityState.Unchanged or EntityState.Modified or EntityState.Deleted)
                {
                    var property = entry.Property(nameof(ICompanyOwned.CompanyId));
                    if (!Equals(property.OriginalValue, property.CurrentValue))
                    {
                        throw Violation(entry, "CompanyId of a tracked entity was modified");
                    }
                }
            }

            // 2. With CompanyId stable, detect the other changes and check every entry that will be written.
            tracker.DetectChanges();
            foreach (var entry in tracker.Entries<ICompanyOwned>())
            {
                if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                {
                    continue;
                }

                if (companyId is null)
                {
                    throw Violation(entry, "no company scope");
                }

                if (entry.Entity.CompanyId == Guid.Empty)
                {
                    throw Violation(entry, "empty CompanyId");
                }

                if (entry.Entity.CompanyId != companyId.Value)
                {
                    throw Violation(entry, "CompanyId is not the scoped company");
                }
            }
        }
        finally
        {
            tracker.AutoDetectChangesEnabled = autoDetect;
        }
    }

    private static CompanyScopeViolationException Violation(EntityEntry<ICompanyOwned> entry, string rule)
    {
        var type = entry.Metadata.ClrType.Name;
        return new CompanyScopeViolationException($"Company scope violation on {type} ({entry.State}): {rule}.")
        {
            EntityType = type,
        };
    }
}
