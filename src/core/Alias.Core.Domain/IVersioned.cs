namespace Alias.Core.Domain;

/// <summary>
/// A record with optimistic concurrency (CRM shared rules §6, TD-04). A new row has version 1; every update adds one. The number
/// is set only by the <c>SaveChanges</c> interceptor of host-built contexts: code reads it and never assigns it.
/// A context built without host options (seeder) does not set it, so the property starts at 1: <c>{ get; private set; } = 1</c>.
/// </summary>
public interface IVersioned
{
    /// <summary>Column <c>version</c>, <c>integer NOT NULL DEFAULT 1</c>, mapped as a concurrency token.</summary>
    int Version { get; }
}
