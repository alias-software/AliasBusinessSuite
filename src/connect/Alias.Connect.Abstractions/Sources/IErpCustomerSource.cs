namespace Alias.Connect.Abstractions.Sources;

/// <summary>
/// Read-only source of ERP customers (ADR-0007). There is deliberately no write method: a write interface needs an
/// approved ADR. Implementations return records changed at or after <see cref="ErpPageRequest.ChangedSince"/> and
/// strictly after <see cref="ErpPageRequest.After"/>, ordered by (<see cref="ErpCustomerRecord.ChangedAt"/>,
/// <see cref="ErpCustomerRecord.ExternalId"/> ordinal), at most <see cref="ErpPageRequest.PageSize"/> records per page.
/// The runtime verifies this contract and fails the run if a page violates it.
/// </summary>
public interface IErpCustomerSource
{
    Task<ErpPage<ErpCustomerRecord>> ReadChangesAsync(ErpPageRequest request, CancellationToken cancellationToken);
}

/// <summary>One page request.</summary>
/// <param name="ChangedSince">Inclusive lower bound on the change timestamp (the stored watermark: overlap read).</param>
/// <param name="After">Exclusive keyset cursor inside one run (the last record of the previous page).</param>
/// <param name="PageSize">Maximum number of records to return.</param>
public sealed record ErpPageRequest(DateTimeOffset? ChangedSince, ErpChangeCursor? After, int PageSize);

/// <summary>Position in the (change timestamp, external id) order.</summary>
public readonly record struct ErpChangeCursor(DateTimeOffset ChangedAt, string ExternalId) : IComparable<ErpChangeCursor>
{
    public int CompareTo(ErpChangeCursor other)
    {
        var byTime = ChangedAt.UtcDateTime.CompareTo(other.ChangedAt.UtcDateTime);
        return byTime != 0 ? byTime : string.CompareOrdinal(ExternalId, other.ExternalId);
    }

    public static bool operator <(ErpChangeCursor left, ErpChangeCursor right) => left.CompareTo(right) < 0;

    public static bool operator >(ErpChangeCursor left, ErpChangeCursor right) => left.CompareTo(right) > 0;

    public static bool operator <=(ErpChangeCursor left, ErpChangeCursor right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ErpChangeCursor left, ErpChangeCursor right) => left.CompareTo(right) >= 0;
}

/// <summary>
/// One ERP customer as read from the source. <see cref="Fields"/> holds the source field values by source field name;
/// the connection profile's field mapping decides which CRM account field each one feeds. ERP data is untrusted input.
/// </summary>
public sealed record ErpCustomerRecord(string ExternalId, DateTimeOffset ChangedAt, IReadOnlyDictionary<string, string?> Fields)
{
    public ErpChangeCursor Cursor => new(ChangedAt, ExternalId);
}

/// <summary>One page of records and whether more records follow.</summary>
public sealed record ErpPage<T>(IReadOnlyList<T> Records, bool HasMore);
