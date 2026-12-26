using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.Companies.Persistence;

/// <summary>
/// Creates module contexts for a component that owns its transactions (a Connect sync run and the CRM port it calls), with
/// the host's company scope: query filters and <see cref="CompanyScopeGuard"/> apply exactly as on the request's own
/// contexts (security gate F-10). The scope is the one of the DI scope that resolved the factory; without a company nothing
/// is read or written. The context does not join the request's unit of work.
/// </summary>
public interface ICompanyScopedDbContextFactory<out TContext>
    where TContext : DbContext
{
    /// <summary>A context on the transaction's connection, enlisted in <paramref name="transaction"/>. The caller disposes it.</summary>
    TContext Create(DbTransaction transaction);
}
