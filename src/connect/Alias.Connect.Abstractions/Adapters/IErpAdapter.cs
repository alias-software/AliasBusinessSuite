using Alias.Connect.Abstractions.Credentials;
using Alias.Connect.Abstractions.Profiles;
using Alias.Connect.Abstractions.Sources;

namespace Alias.Connect.Abstractions.Adapters;

/// <summary>
/// An ERP adapter (ADR-0007 "Contracts and adapters"): a separate assembly selected per connection profile, with its
/// version-specific behaviour inside. The runtime knows adapters only through this interface; products never reference
/// an adapter.
/// </summary>
public interface IErpAdapter
{
    /// <summary>Value of <c>connect.connections.adapter_type</c> this adapter serves (e.g. <c>mock</c>).</summary>
    string AdapterType { get; }

    bool SupportsProfile(string adapterProfile);

    /// <summary>The documented default customer mapping (with ownership) of a supported version profile.</summary>
    IReadOnlyList<FieldMapping> DefaultCustomerMapping(string adapterProfile);

    /// <summary>A read-only customer source for one run. The credential is used by the adapter only, never stored.</summary>
    IErpCustomerSource CreateCustomerSource(ErpConnectionProfile profile, ErpCredential credential);
}
