namespace Alias.Connect.Abstractions.Profiles;

/// <summary>
/// Everything an adapter needs to know about one connection (ADR-0007 "Connections"): adapter type, adapter version
/// profile, non-secret settings, the <b>reference</b> to the credential (never the credential) and the customer field
/// mapping with ownership. Built by the runtime from <c>connect.connections</c>.
/// </summary>
public sealed record ErpConnectionProfile(
    Guid ConnectionId,
    Guid CompanyId,
    string AdapterType,
    string AdapterProfile,
    IReadOnlyDictionary<string, string> Settings,
    string? CredentialReference,
    IReadOnlyList<FieldMapping> CustomerMapping);

/// <summary>Who owns a mapped field (ADR-0007 "Field ownership").</summary>
public enum FieldOwner
{
    /// <summary>The ERP is the source of truth: a sync may overwrite the CRM value (and audits the change).</summary>
    Erp,

    /// <summary>ALIAS is the source of truth: a sync never overwrites an existing CRM value.</summary>
    Alias,
}

/// <summary>CRM account fields a customer sync may feed (M1 §3, D-10). Ids and metadata are server-managed, never mapped.</summary>
public enum AccountField
{
    Name,
    Code,
    Ice,
    Email,
    Phone,
    City,
    CountryCode,
}

/// <summary>
/// One mapped field: ERP source field name → CRM account field, with its owner. Real ERP mappings come from documented
/// interfaces and product-owner validation, never guesses (ADR-0007); in M1 only the synthetic mock profile exists.
/// </summary>
public sealed record FieldMapping(string SourceField, AccountField Target, FieldOwner Owner);
