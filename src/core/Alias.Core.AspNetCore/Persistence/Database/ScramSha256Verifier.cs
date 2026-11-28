using System.Security.Cryptography;
using System.Text;

namespace Alias.Core.AspNetCore.Persistence.Database;

/// <summary>
/// Computes a PostgreSQL SCRAM-SHA-256 password verifier (RFC 5802 / RFC 7677, the format stored in
/// <c>pg_authid.rolpassword</c>) on the client, so <c>ALTER ROLE ... PASSWORD</c> never sends the plaintext password
/// to the server (it cannot end up in server logs or <c>pg_stat_statements</c>).
/// </summary>
public static class ScramSha256Verifier
{
    public const int Iterations = 4096;

    private const int SaltLength = 16;

    private const int MinimumPasswordLength = 16;

    /// <summary>
    /// Returns <c>SCRAM-SHA-256$iterations:salt$StoredKey:ServerKey</c>. Passwords must be printable ASCII (SASLprep is then the
    /// identity, so the verifier matches what PostgreSQL computes) and at least 16 characters long.
    /// </summary>
    public static string Create(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length < MinimumPasswordLength)
        {
            throw new ArgumentException($"Database role passwords must have at least {MinimumPasswordLength} characters.", nameof(password));
        }

        if (password.Any(c => c is < '!' or > '~'))
        {
            throw new ArgumentException("Database role passwords must be printable ASCII without spaces.", nameof(password));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltLength);
        return Create(password, salt, Iterations);
    }

    /// <summary>Deterministic form for tests (RFC 7677 test vector) — production code uses <see cref="Create(string)"/>.</summary>
    public static string Create(string password, byte[] salt, int iterations)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(salt);
        var passwordBytes = Encoding.UTF8.GetBytes(password);
        var saltedPassword = Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, iterations, HashAlgorithmName.SHA256, 32);
        var clientKey = HMACSHA256.HashData(saltedPassword, "Client Key"u8);
        var storedKey = SHA256.HashData(clientKey);
        var serverKey = HMACSHA256.HashData(saltedPassword, "Server Key"u8);
        CryptographicOperations.ZeroMemory(passwordBytes);
        CryptographicOperations.ZeroMemory(saltedPassword);
        CryptographicOperations.ZeroMemory(clientKey);
        return string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"SCRAM-SHA-256${iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(storedKey)}:{Convert.ToBase64String(serverKey)}");
    }
}
