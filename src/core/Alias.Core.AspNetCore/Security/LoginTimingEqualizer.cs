using System.Security.Cryptography;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Verifies the presented password against a throw-away hash (same hasher settings as Identity) when no real verification
/// happens (unknown, disabled or locked-out account), so the login response time does not reveal which case occurred.
/// Singleton.
/// </summary>
internal sealed class LoginTimingEqualizer
{
    private static readonly AliasUser Nobody = new() { DisplayName = "nobody" };

    private readonly PasswordHasher<AliasUser> _hasher;

    private readonly Lazy<string> _hash;

    public LoginTimingEqualizer(IOptions<PasswordHasherOptions> options)
    {
        _hasher = new PasswordHasher<AliasUser>(options);
        _hash = new Lazy<string>(
            () => _hasher.HashPassword(Nobody, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public void Verify(string password) => _ = _hasher.VerifyHashedPassword(Nobody, _hash.Value, password);
}
