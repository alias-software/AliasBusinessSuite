using Microsoft.AspNetCore.Identity;

namespace Alias.Core.Identity;

/// <summary>A user of the tenant (ASP.NET Core Identity, ADR-0005). Access to companies comes from memberships.</summary>
public sealed class AliasUser : IdentityUser<Guid>
{
    public AliasUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString("N");
    }

    public required string DisplayName { get; set; }

    /// <summary>A disabled user cannot sign in and existing sessions are rejected (ADR-0005, AT-M1-17).</summary>
    public bool IsDisabled { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
