using Alias.Crm.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Alias.Crm.Persistence;

/// <summary>
/// The alphabetical order of account names: one order for every user and every database locale. It applies to the ordering
/// and its index, not to the column, so equality and search keep the column's own collation.
/// </summary>
internal static class AccountNames
{
    /// <summary>
    /// PostgreSQL's collation for the root locale of ICU: language-neutral and deterministic. Its order can change with the
    /// version of ICU: the index must then be rebuilt.
    /// </summary>
    public const string OrderCollation = "und-x-icu";

    /// <summary>
    /// By name, then by id, so that a page never depends on how PostgreSQL returns equal names. The index on (company, name,
    /// id) serves exactly this order.
    /// </summary>
    public static IOrderedQueryable<Account> InNameOrder(this IQueryable<Account> accounts) =>
        accounts.OrderBy(a => EF.Functions.Collate(a.Name, OrderCollation)).ThenBy(a => a.Id);
}
