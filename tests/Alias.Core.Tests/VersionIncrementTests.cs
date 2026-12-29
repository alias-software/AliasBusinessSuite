using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Alias.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.Tests;

/// <summary>The version increment on SaveChanges (CRM shared rules §6, TD-04). No database: the tracked entries are checked.</summary>
public sealed class VersionIncrementTests
{
    [Fact(DisplayName = "M2 F1 a new row has version 1, whatever the code assigned")]
    public void NewRowHasVersionOne()
    {
        using var db = new RowContext();
        var row = new Row { Version = 7 };
        db.Add(row);

        VersionIncrement.Apply(db);

        Assert.Equal(1, row.Version);
    }

    [Fact(DisplayName = "M2 F1 a changed row gets the version read plus one, once, whatever the code assigned")]
    public void ChangedRowAddsOne()
    {
        using var db = new RowContext();
        var row = new Row { Version = 4 };
        db.Attach(row);
        row.Name = "changed";
        row.Version = 99;

        VersionIncrement.Apply(db);
        VersionIncrement.Apply(db);

        Assert.Equal(5, row.Version);
        Assert.Equal(4, db.Entry(row).Property(r => r.Version).OriginalValue);
        Assert.Equal(EntityState.Modified, db.Entry(row).State);
    }

    [Fact(DisplayName = "M2 F1 a row that did not change keeps its version, even when the code assigned one")]
    public void UnchangedRowIsNotWritten()
    {
        using var db = new RowContext();
        var row = new Row { Version = 4 };
        db.Attach(row);
        row.Version = 99;

        VersionIncrement.Apply(db);

        Assert.Equal(4, row.Version);
        Assert.Equal(EntityState.Unchanged, db.Entry(row).State);
    }

    [Fact(DisplayName = "M2 F1 a deleted row keeps the version read, which the DELETE compares")]
    public void DeletedRowKeepsItsVersion()
    {
        using var db = new RowContext();
        var row = new Row { Version = 4 };
        db.Remove(row);

        VersionIncrement.Apply(db);

        Assert.Equal(4, db.Entry(row).Property(r => r.Version).OriginalValue);
    }

    [Fact(DisplayName = "M2 F1 the version is a concurrency token with the database default 1")]
    public void MapsVersion()
    {
        using var db = new RowContext();

        var version = db.Model.FindEntityType(typeof(Row))!.FindProperty(nameof(Row.Version))!;

        Assert.True(version.IsConcurrencyToken);
        Assert.Equal(1, version.GetDefaultValue());
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, version.ValueGenerated);
    }

    private sealed class Row : ICompanyOwned, IVersioned
    {
        public Guid Id { get; set; } = Guid.CreateVersion7();

        public Guid CompanyId { get; set; } = Guid.CreateVersion7();

        public string Name { get; set; } = string.Empty;

        public int Version { get; set; }
    }

    private sealed class RowContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseNpgsql("Host=unused");

        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Row>().IsVersioned();
    }
}
