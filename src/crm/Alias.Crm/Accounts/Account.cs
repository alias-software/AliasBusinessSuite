using System.Text.Json.Serialization;
using Alias.Core.Companies;

namespace Alias.Crm.Accounts;

/// <summary>Origin of an account (M1 §3, D-10); the member names are the wire values.</summary>
public enum AccountSource
{
    [JsonStringEnumMemberName("manual")]
    Manual,

    [JsonStringEnumMemberName("erp")]
    Erp,
}

/// <summary>
/// A CRM customer account (M1 §3, D-10). Company ownership and created/updated metadata are server-managed;
/// ERP references live in <c>connect.external_links</c>, not here.
/// </summary>
public sealed class Account : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    /// <summary>Required, 2–200 characters.</summary>
    public required string Name { get; set; }

    /// <summary>Optional, at most 30 characters, kept as typed in NFC; unique per company whatever the case (D-40).</summary>
    public string? Code { get; set; }

    /// <summary>Moroccan ICE: exactly 15 digits when provided, stored as text (leading zeros preserved).</summary>
    public string? Ice { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? City { get; set; }

    /// <summary>ISO 3166-1 alpha-2, default <c>MA</c>.</summary>
    public string CountryCode { get; set; } = "MA";

    public AccountSource Source { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Creating user; null when created by a system actor (e.g. <c>system:connect</c>, recorded in the audit trail).</summary>
    public Guid? CreatedBy { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }
}
