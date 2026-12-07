using Alias.Core.AspNetCore.Persistence;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Identity updates of <see cref="AliasUser"/> under concurrency (review H-01): Identity reports an optimistic-concurrency
/// conflict (another request changed the user since it was loaded) as <c>ConcurrencyFailure</c>. The user is reloaded from
/// the database and the operation retried, so parallel requests on one account are all applied (failed-login counting,
/// security stamp changes). After <see cref="MaxAttempts"/> conflicts the last result is returned.
/// </summary>
internal static class IdentityUpdates
{
    public const int MaxAttempts = 5;

    private static readonly string ConcurrencyFailureCode = new IdentityErrorDescriber().ConcurrencyFailure().Code;

    public static async Task<IdentityResult> WithRetryAsync(
        CoreDbContext db,
        AliasUser user,
        Func<AliasUser, Task<IdentityResult>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(operation);
        var result = await operation(user).ConfigureAwait(false);
        for (var attempt = 1; attempt < MaxAttempts && IsConcurrencyFailure(result); attempt++)
        {
            await db.Entry(user).ReloadAsync(cancellationToken).ConfigureAwait(false);
            result = await operation(user).ConfigureAwait(false);
        }

        return result;
    }

    public static bool IsConcurrencyFailure(IdentityResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return !result.Succeeded && result.Errors.Any(e => e.Code == ConcurrencyFailureCode);
    }
}
