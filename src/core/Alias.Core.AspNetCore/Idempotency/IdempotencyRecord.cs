using Alias.Core.Companies;

namespace Alias.Core.AspNetCore.Idempotency;

/// <summary>
/// A stored idempotent request (ADR-0008), scoped by principal, company, operation and key. Company-owned.
/// </summary>
public sealed class IdempotencyRecord : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid PrincipalId { get; set; }

    /// <summary>Operation name, e.g. <c>crm.accounts.create</c>.</summary>
    public required string Operation { get; set; }

    /// <summary>The client's <c>Idempotency-Key</c> header value.</summary>
    public required string Key { get; set; }

    /// <summary>SHA-256 (32 bytes) of the canonicalised request.</summary>
#pragma warning disable CA1819 // Fixed-size hash mapped to bytea; a byte array is the EF Core representation.
    public required byte[] RequestFingerprint { get; set; }
#pragma warning restore CA1819

    /// <summary>Null while the original request is still in flight.</summary>
    public int? ResponseStatusCode { get; set; }

    /// <summary>Replayed response headers (e.g. <c>Location</c>) as JSON.</summary>
    public string? ResponseHeaders { get; set; }

    /// <summary>Replayed response body (JSON).</summary>
    public string? ResponseBody { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
