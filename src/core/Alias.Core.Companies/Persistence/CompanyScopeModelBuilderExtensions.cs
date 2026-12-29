using Alias.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Alias.Core.Companies.Persistence;

/// <summary>Model conventions for company-owned tables (ADR-0004 §4–§6).</summary>
public static class CompanyScopeModelBuilderExtensions
{
    /// <summary>Maps <see cref="CompanyReference"/> onto <c>core.companies</c>, excluded from this module's migrations.</summary>
    public static ModelBuilder MapCoreCompanyReference(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<CompanyReference>(company =>
        {
            company.ToTable("companies", "core", table => table.ExcludeFromMigrations());
            company.HasKey(c => c.Id);
            company.Property(c => c.Id).ValueGeneratedNever();
        });
        return modelBuilder;
    }

    /// <summary>
    /// Marks an entity as company-owned: client-generated UUIDv7 id, unique key <c>(company_id, id)</c>, and a
    /// foreign key <c>company_id</c> to <typeparamref name="TCompany"/> (the real <see cref="Company"/> in Core,
    /// <see cref="CompanyReference"/> elsewhere). The immutability trigger is created by the module's migration.
    /// <c>company_id</c> is a concurrency token (security review round 2 F-01): every UPDATE and DELETE adds
    /// <c>AND company_id = @original</c>, so an entity attached with the active company and another company's id matches
    /// no row (EF then throws <see cref="DbUpdateConcurrencyException"/>). No schema change.
    /// </summary>
    public static EntityTypeBuilder<TEntity> IsCompanyOwned<TEntity, TCompany>(this EntityTypeBuilder<TEntity> entity)
        where TEntity : class, ICompanyOwned
        where TCompany : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.HasKey(nameof(ICompanyOwned.Id));
        entity.Property(nameof(ICompanyOwned.Id)).ValueGeneratedNever();
        entity.HasAlternateKey(nameof(ICompanyOwned.CompanyId), nameof(ICompanyOwned.Id));
        entity.Property(nameof(ICompanyOwned.CompanyId)).IsConcurrencyToken();
        entity.HasOne<TCompany>()
            .WithMany()
            .HasForeignKey(nameof(ICompanyOwned.CompanyId))
            .OnDelete(DeleteBehavior.Restrict);
        return entity;
    }

    /// <summary>
    /// Maps <see cref="IVersioned.Version"/> as a concurrency token next to <c>company_id</c> (CRM shared rules §6): every UPDATE and
    /// DELETE adds <c>AND version = @original</c>. The database default gives the rows that exist before the column the
    /// version 1; EF always sends the value.
    /// </summary>
    public static EntityTypeBuilder<TEntity> IsVersioned<TEntity>(this EntityTypeBuilder<TEntity> entity)
        where TEntity : class, ICompanyOwned, IVersioned
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.Property(nameof(IVersioned.Version)).HasDefaultValue(1).ValueGeneratedNever().IsConcurrencyToken();
        return entity;
    }

    /// <summary>
    /// Declares a company-scoped reference: composite foreign key <c>(company_id, parentIdProperty)</c> to
    /// <c><typeparamref name="TParent"/>(company_id, id)</c>, so the database refuses a child row that points to
    /// another company's parent (ADR-0004 §4).
    /// </summary>
    public static EntityTypeBuilder<TEntity> HasCompanyScopedParent<TEntity, TParent>(
        this EntityTypeBuilder<TEntity> entity,
        string parentIdProperty)
        where TEntity : class, ICompanyOwned
        where TParent : class, ICompanyOwned
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.HasOne<TParent>()
            .WithMany()
            .HasForeignKey(nameof(ICompanyOwned.CompanyId), parentIdProperty)
            .HasPrincipalKey(nameof(ICompanyOwned.CompanyId), nameof(ICompanyOwned.Id))
            .OnDelete(DeleteBehavior.Restrict);
        return entity;
    }
}
