using System.Text;
using Alias.Connect.Abstractions.Credentials;

namespace Alias.Connect.Runtime;

/// <summary>
/// Removes a run's credential from any text before it reaches logs, run records, errors or dead letters (ADR-0007,
/// threat model I2/I4). Covers the raw value and its URL-encoded and Base64 forms (common in connection strings and
/// driver errors). Redaction happens before truncation, so a cut can never expose part of a credential.
/// </summary>
internal sealed class CredentialRedactor
{
    public const string Replacement = ErpCredential.Placeholder;

    private readonly string[] _forms;

    public CredentialRedactor(ErpCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);
        var raw = credential.Reveal();
        _forms = new[] { raw, Uri.EscapeDataString(raw), Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)) }
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(form => form.Length)
            .ToArray();
    }

    private CredentialRedactor()
    {
        _forms = Array.Empty<string>();
    }

    /// <summary>No credential known (yet): text is returned unchanged.</summary>
    public static CredentialRedactor None { get; } = new();

    public string Redact(string? text, int maxLength = int.MaxValue)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        foreach (var form in _forms)
        {
            text = text.Replace(form, Replacement, StringComparison.Ordinal);
        }

        return text.Length <= maxLength ? text : text[..maxLength];
    }

    public bool Contains(string? text) =>
        !string.IsNullOrEmpty(text) && _forms.Any(form => text.Contains(form, StringComparison.Ordinal));
}
