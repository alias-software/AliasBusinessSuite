namespace Alias.Connect.Abstractions.Credentials;

/// <summary>
/// A credential resolved from the secret store for one run. It is never stored in the database (connections hold a
/// <b>reference</b> only) and never formatted: <see cref="ToString"/> returns a fixed placeholder so that accidental
/// logging, string interpolation or serialisation of the object cannot leak it. Adapters call <see cref="Reveal"/> at
/// the point of use only.
/// </summary>
public sealed class ErpCredential
{
    public const string Placeholder = "[REDACTED]";

    private readonly string _value;

    public ErpCredential(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        _value = value;
    }

    /// <summary>The credential value. Never log, persist or put it in an exception message.</summary>
    public string Reveal() => _value;

    public override string ToString() => Placeholder;
}

/// <summary>Resolves a connection's credential reference (e.g. <c>env:ALIAS_MOCK_ERP_CREDENTIAL</c>) to a credential.</summary>
public interface ICredentialResolver
{
    /// <summary>The credential, or null when the reference is not allowed or names no value.</summary>
    ValueTask<ErpCredential?> ResolveAsync(string credentialReference, CancellationToken cancellationToken);
}
