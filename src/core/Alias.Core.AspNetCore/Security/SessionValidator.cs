using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Session revalidation on every request (ADR-0005, AT-M1-17; validation interval 0). The cookie is accepted only if,
/// in the database now: the user exists, is not disabled, still has at least one membership, and the security stamp equals
/// the one captured at login (password change, logout and admin revoke change it); and if the 12 h absolute lifetime from
/// login has not elapsed (host <see cref="TimeProvider"/>). Otherwise the principal is rejected and the cookie deleted.
/// One query per request; the authentication result is cached for the request by the cookie handler.
/// </summary>
internal static class SessionValidator
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var principal = context.Principal;
        var services = context.HttpContext.RequestServices;
        var userId = principal?.FindUserId();
        var stamp = principal?.FindFirst(AliasClaimTypes.SecurityStamp)?.Value;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        if (userId is null || string.IsNullOrEmpty(stamp) || !WithinAbsoluteLifetime(principal!.FindFirst(AliasClaimTypes.LoginAt)?.Value, now))
        {
            await RejectAsync(context).ConfigureAwait(false);
            return;
        }

        var db = services.GetRequiredService<CoreDbContext>();
        var state = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId.Value)
            .Select(u => new
            {
                u.SecurityStamp,
                u.IsDisabled,
                HasMembership = db.Memberships.Any(m => m.UserId == u.Id),
            })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted)
            .ConfigureAwait(false);

        if (state is null || state.IsDisabled || !state.HasMembership || !StampsEqual(state.SecurityStamp, stamp))
        {
            await RejectAsync(context).ConfigureAwait(false);
        }
    }

    internal static bool WithinAbsoluteLifetime(string? loginAtUnixSeconds, DateTimeOffset now)
    {
        if (!long.TryParse(loginAtUnixSeconds, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return false;
        }

        var loginAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return now < loginAt + AliasSession.AbsoluteLifetime;
    }

    private static bool StampsEqual(string? stored, string presented) =>
        stored is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(presented));

    private static async Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name).ConfigureAwait(false);
    }
}
