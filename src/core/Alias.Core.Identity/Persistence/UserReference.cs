using Microsoft.EntityFrameworkCore;

namespace Alias.Core.Identity.Persistence;

/// <summary>
/// Key-only view of <c>core.users</c> for modules other than Core, used for <c>created_by</c>/<c>updated_by</c>
/// foreign keys. Excluded from those modules' migrations.
/// </summary>
public sealed class UserReference
{
    public Guid Id { get; private set; }
}

/// <summary>Mapping helper for <see cref="UserReference"/>.</summary>
public static class UserReferenceModelBuilderExtensions
{
    public static ModelBuilder MapCoreUserReference(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<UserReference>(user =>
        {
            user.ToTable("users", "core", table => table.ExcludeFromMigrations());
            user.HasKey(u => u.Id);
            user.Property(u => u.Id).ValueGeneratedNever();
        });
        return modelBuilder;
    }
}
