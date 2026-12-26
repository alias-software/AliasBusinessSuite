namespace Alias.Connect.Runtime;

/// <summary>
/// Binds an <c>env:</c> credential reference to its connection (review F5): the only variable a connection may read is
/// <c>ALIAS_ERP_&lt;connection id, 32 upper-case hex digits&gt;_CREDENTIAL</c>, so editing a connection's reference can never
/// make it use the credential of another connection or company. Checked before the resolver runs, so no value is read for a
/// refused reference. A scheme added by the host or a test (<see cref="CredentialResolver.WithScheme"/>) must bind its own
/// names; the CRM host adds none.
/// </summary>
public static class CredentialBinding
{
    private const string EnvironmentPrefix = CredentialResolver.EnvironmentScheme + ":";

    /// <summary>The credential reference of a connection, stored in <c>connect.connections.secret_reference</c>.</summary>
    public static string EnvironmentReference(Guid connectionId) =>
        EnvironmentPrefix + "ALIAS_ERP_" + connectionId.ToString("N").ToUpperInvariant() + "_CREDENTIAL";

    /// <summary>False for an <c>env:</c> reference that is not the connection's own.</summary>
    public static bool IsAllowed(Guid connectionId, string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return !reference.StartsWith(EnvironmentPrefix, StringComparison.Ordinal)
            || string.Equals(reference, EnvironmentReference(connectionId), StringComparison.Ordinal);
    }
}
