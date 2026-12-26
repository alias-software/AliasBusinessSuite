using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Abstractions.Credentials;
using Alias.Connect.Abstractions.Profiles;
using Alias.Connect.Abstractions.Sources;

namespace Alias.Connect.Adapters.Mock;

/// <summary>
/// Entry point of the synthetic mock ERP adapter (M1, ADR-0007): adapter type <see cref="Type"/>, version profile
/// <see cref="ProfileV1"/>. In-process, no network, clearly fictitious data. Everything else in this assembly is internal.
/// The mapping below is defined by the synthetic fixture (M1 §3) — it is <b>not</b> a Sage mapping.
/// </summary>
public sealed class MockErpAdapter : IErpAdapter
{
    public const string Type = "mock";

    public const string ProfileV1 = "mock-v1";

    private static readonly FieldMapping[] MappingV1 =
    [
        new(MockErp.Fields.Name, AccountField.Name, FieldOwner.Erp),
        new(MockErp.Fields.Code, AccountField.Code, FieldOwner.Erp),
        new(MockErp.Fields.Ice, AccountField.Ice, FieldOwner.Erp),
        new(MockErp.Fields.Email, AccountField.Email, FieldOwner.Erp),
        new(MockErp.Fields.Phone, AccountField.Phone, FieldOwner.Erp),
        new(MockErp.Fields.City, AccountField.City, FieldOwner.Erp),
        new(MockErp.Fields.Country, AccountField.CountryCode, FieldOwner.Erp),
    ];

    private readonly MockErp _erp;

    /// <summary>The demo adapter: synthetic fixture <c>synthetic-customers-v1</c>, no faults, any non-empty credential.</summary>
    public MockErpAdapter()
        : this(MockErp.SyntheticV1())
    {
    }

    internal MockErpAdapter(MockErp erp)
    {
        _erp = erp;
    }

    public string AdapterType => Type;

    public bool SupportsProfile(string adapterProfile) => string.Equals(adapterProfile, ProfileV1, StringComparison.Ordinal);

    public IReadOnlyList<FieldMapping> DefaultCustomerMapping(string adapterProfile) =>
        SupportsProfile(adapterProfile)
            ? MappingV1
            : throw new ArgumentException("Unsupported mock adapter profile.", nameof(adapterProfile));

    public IErpCustomerSource CreateCustomerSource(ErpConnectionProfile profile, ErpCredential credential)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(credential);
        if (!SupportsProfile(profile.AdapterProfile))
        {
            throw new ArgumentException("Unsupported mock adapter profile.", nameof(profile));
        }

        return new MockCustomerSource(_erp, credential);
    }
}
