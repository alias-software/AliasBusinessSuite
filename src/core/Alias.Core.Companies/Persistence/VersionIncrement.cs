using Alias.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Alias.Core.Companies.Persistence;

/// <summary>
/// Sets <see cref="IVersioned.Version"/> when a host-built context saves (CRM shared rules §6): 1 for a new row, the version read
/// plus one for a changed row. Whatever the code assigned is replaced, so a request can never choose a version. Counted from
/// the value read, not from the current one: saving again after a failure does not add two. Installed with the company guard
/// by <see cref="CompanyScopeDbContextOptionsExtensions.UseCompanyScope"/>, so the ERP port has it too. Stateless.
/// </summary>
public sealed class VersionIncrement : SaveChangesInterceptor
{
    private const int First = 1;

    private VersionIncrement()
    {
    }

    public static VersionIncrement Instance { get; } = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Apply(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Apply(eventData.Context);
        return ValueTask.FromResult(result);
    }

    /// <summary>Sets the version of every tracked entry that will be inserted or updated.</summary>
    public static void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        // Before change detection: an assigned version must not make an unchanged row look changed.
        var tracker = context.ChangeTracker;
        var autoDetect = tracker.AutoDetectChangesEnabled;
        tracker.AutoDetectChangesEnabled = false;
        try
        {
            foreach (var entry in tracker.Entries<IVersioned>().Where(static e => e.State is EntityState.Unchanged or EntityState.Modified))
            {
                var version = entry.Property(nameof(IVersioned.Version));
                version.CurrentValue = version.OriginalValue;
            }

            tracker.DetectChanges();
            foreach (var entry in tracker.Entries<IVersioned>().ToList())
            {
                var version = entry.Property(nameof(IVersioned.Version));
                if (entry.State == EntityState.Added)
                {
                    version.CurrentValue = First;
                }
                else if (entry.State == EntityState.Modified)
                {
                    version.CurrentValue = (int)version.OriginalValue! + 1;
                }
            }
        }
        finally
        {
            tracker.AutoDetectChangesEnabled = autoDetect;
        }
    }
}
