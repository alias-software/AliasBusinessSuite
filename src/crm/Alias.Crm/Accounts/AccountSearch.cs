using Alias.Core.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Alias.Crm.Accounts;

/// <summary>The search of the account list.</summary>
internal static class AccountSearch
{
    /// <summary>
    /// The accounts whose name or code contains the text. Codes are stored in NFC (D-40), names as typed: a name is also
    /// searched with the text as typed when that is not in NFC.
    /// </summary>
    public static IQueryable<Account> Matching(this IQueryable<Account> accounts, SearchTerm term)
    {
        ArgumentNullException.ThrowIfNull(term);
        var pattern = LikePattern.Contains(term.Nfc);
        if (string.Equals(term.Typed, term.Nfc, StringComparison.Ordinal))
        {
            return accounts.Where(a =>
                EF.Functions.ILike(a.Name, pattern, LikePattern.Escape)
                || (a.Code != null && EF.Functions.ILike(a.Code, pattern, LikePattern.Escape)));
        }

        var typedPattern = LikePattern.Contains(term.Typed);
        return accounts.Where(a =>
            EF.Functions.ILike(a.Name, pattern, LikePattern.Escape)
            || EF.Functions.ILike(a.Name, typedPattern, LikePattern.Escape)
            || (a.Code != null && EF.Functions.ILike(a.Code, pattern, LikePattern.Escape)));
    }
}
