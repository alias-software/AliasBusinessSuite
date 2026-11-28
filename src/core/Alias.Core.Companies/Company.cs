namespace Alias.Core.Companies;

/// <summary>A legal entity inside the tenant (ADR-0004). Business data always belongs to exactly one company.</summary>
public sealed class Company
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
