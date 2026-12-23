using System.Security.Cryptography;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Identity;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Verifies the presented password against a throw-away hash made by Identity's own <see cref="IPasswordHasher{TUser}"/>
/// when no real verification happens (unknown, disabled or locked-out account), so the login response time does not reveal
/// which case occurred. Scoped like the hasher; the throw-away hash is computed once per process.
/// </summary>
internal sealed class LoginTimingEqualizer
{
    private static readonly AliasUser Nobody = new() { DisplayName = "nobody" };

    private static string? _hash;

    private readonly IPasswordHasher<AliasUser> _hasher;

    public LoginTimingEqualizer(IPasswordHasher<AliasUser> hasher)
    {
        _hasher = hasher;
    }

    public void Verify(string password)
    {
        var hash = Volatile.Read(ref _hash);
        if (hash is null)
        {
            hash = _hasher.HashPassword(Nobody, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            hash = Interlocked.CompareExchange(ref _hash, hash, null) ?? hash;
        }

        _ = _hasher.VerifyHashedPassword(Nobody, hash, password);
    }
}
