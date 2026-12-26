using System.Data.Common;
using Alias.Core.Companies;
using Alias.Core.Companies.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Persistence;

/// <summary>
/// Host implementation of <see cref="ICompanyScopedDbContextFactory{TContext}"/>, registered for every context added with
/// <see cref="AliasDbContextOptions.AddAliasDbContext{TContext}"/>. Unlike the DI contexts, its contexts have no
/// unit-of-work enlistment (they belong to the given transaction) and no logger factory: EF would log database exceptions as
/// objects, and a sync logs redacted text only (T06a decision).
/// </summary>
internal sealed class CompanyScopedDbContextFactory<TContext> : ICompanyScopedDbContextFactory<TContext>
    where TContext : DbContext
{
    private readonly ICompanyScope _scope;

    public CompanyScopedDbContextFactory(ICompanyScope scope)
    {
        _scope = scope;
    }

    public TContext Create(DbTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        var connection = transaction.Connection
            ?? throw new ArgumentException("The transaction is no longer usable (it has no connection).", nameof(transaction));
        var options = new DbContextOptionsBuilder<TContext>();
        options.UseNpgsql(connection);
        options.UseCompanyScope(_scope);
        var context = (TContext)Activator.CreateInstance(typeof(TContext), options.Options)!;
        try
        {
            context.Database.UseTransaction(transaction);
            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }
}
