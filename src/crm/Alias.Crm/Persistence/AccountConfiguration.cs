using Alias.Core.Companies.Persistence;
using Alias.Core.Identity.Persistence;
using Alias.Crm.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Alias.Crm.Persistence;

/// <summary>Mapping of <see cref="Account"/>: one class per entity (TD-11). The company filter is added by <see cref="CrmDbContext"/>.</summary>
internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    private static readonly ValueConverter<AccountSource, string> SourceConverter = new(
        source => source == AccountSource.Erp ? "erp" : "manual",
        value => value == "erp" ? AccountSource.Erp : AccountSource.Manual);

    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts", t =>
        {
            t.HasCheckConstraint("ck_accounts_name_length", "char_length(name) BETWEEN 2 AND 200");
            t.HasCheckConstraint("ck_accounts_code_length", "code IS NULL OR char_length(code) BETWEEN 1 AND 30");
            t.HasCheckConstraint("ck_accounts_ice_format", "ice ~ '^[0-9]{15}$'");
            t.HasCheckConstraint("ck_accounts_country_code_format", "country_code ~ '^[A-Z]{2}$'");
            t.HasCheckConstraint("ck_accounts_source", "source IN ('manual', 'erp')");
        });
        builder.IsCompanyOwned<Account, CompanyReference>();
        builder.Property(a => a.Name).HasMaxLength(200);
        builder.Property(a => a.Code).HasMaxLength(30);

        // No length limit: a folded code can be longer than the code.
        builder.Property<string>(AccountCodes.KeyProperty)
            .HasColumnType("text")
            .UseCollation("C")
            .HasComputedColumnSql(AccountCodes.KeySql, stored: true)
            .IsRequired(false);
        builder.Property(a => a.Ice).HasColumnType("text");
        builder.Property(a => a.Email).HasMaxLength(254);
        builder.Property(a => a.Phone).HasMaxLength(30);
        builder.Property(a => a.City).HasMaxLength(100);
        builder.Property(a => a.CountryCode).HasColumnType("char(2)").HasDefaultValue("MA");
        builder.Property(a => a.Source).HasConversion(SourceConverter).HasMaxLength(16);
        builder.HasOne<UserReference>().WithMany().HasForeignKey(a => a.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserReference>().WithMany().HasForeignKey(a => a.UpdatedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(nameof(Account.CompanyId), AccountCodes.KeyProperty)
            .IsUnique()
            .HasFilter("code IS NOT NULL")
            .HasDatabaseName(CrmDbContext.AccountCodeIndex);

        // The order of the account list. A null keeps the column's collation (Npgsql's signature does not say it accepts one).
        builder.HasIndex(a => new { a.CompanyId, a.Name, a.Id }).UseCollation(null!, AccountNames.OrderCollation, null!);
    }
}
