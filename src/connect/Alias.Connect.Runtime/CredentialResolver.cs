using System.Collections.Frozen;
using System.Text.RegularExpressions;
using Alias.Connect.Abstractions.Credentials;

namespace Alias.Connect.Runtime;

/// <summary>
/// Resolves <c>scheme:name</c> credential references. Built in: <c>env:NAME</c>, restricted to variables named
/// <c>ALIAS_…ERP…</c> so that a connection's reference can never read another
/// process secret (database passwords, the seed password, <c>PATH</c>…). Further schemes are added by the host (e.g.
/// <c>config:</c> over user-secrets) or by tests (in-memory fixture). Unknown schemes, disallowed names and empty values
/// resolve to null. Values are never logged. Which variable a given connection may use is decided by <see cref="CredentialBinding"/>.
/// </summary>
public sealed partial class CredentialResolver : ICredentialResolver
{
    public const string EnvironmentScheme = "env";

    private readonly FrozenDictionary<string, Func<string, string?>> _schemes;

    private CredentialResolver(IDictionary<string, Func<string, string?>> schemes)
    {
        _schemes = schemes.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>A resolver with the <c>env:</c> scheme only.</summary>
    public static CredentialResolver FromEnvironment() =>
        new(new Dictionary<string, Func<string, string?>>(StringComparer.Ordinal)
        {
            [EnvironmentScheme] = name => IsAllowedEnvironmentVariable(name) ? Environment.GetEnvironmentVariable(name) : null,
        });

    public static bool IsAllowedEnvironmentVariable(string name) => AllowedEnvironmentVariable().IsMatch(name);

    /// <summary>A copy of this resolver with one more scheme (<paramref name="lookup"/> receives the part after the colon).</summary>
    public CredentialResolver WithScheme(string scheme, Func<string, string?> lookup)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scheme);
        ArgumentNullException.ThrowIfNull(lookup);
        if (string.Equals(scheme, EnvironmentScheme, StringComparison.Ordinal))
        {
            throw new ArgumentException("The env scheme is built in and cannot be replaced.", nameof(scheme));
        }

        var schemes = new Dictionary<string, Func<string, string?>>(_schemes, StringComparer.Ordinal) { [scheme] = lookup };
        return new CredentialResolver(schemes);
    }

    public ValueTask<ErpCredential?> ResolveAsync(string credentialReference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentialReference);
        var separator = credentialReference.IndexOf(':', StringComparison.Ordinal);
        if (separator <= 0 || separator == credentialReference.Length - 1
            || !_schemes.TryGetValue(credentialReference[..separator], out var lookup))
        {
            return ValueTask.FromResult<ErpCredential?>(null);
        }

        var value = lookup(credentialReference[(separator + 1)..]);
        return ValueTask.FromResult(string.IsNullOrWhiteSpace(value) ? null : new ErpCredential(value));
    }

    [GeneratedRegex(@"^ALIAS_(?:[A-Z0-9]+_)*ERP(?:_[A-Z0-9]+)*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AllowedEnvironmentVariable();
}
