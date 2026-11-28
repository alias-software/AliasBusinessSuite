using Alias.Core.Companies;

namespace Alias.Core.Identity;

/// <summary>A tenant-wide permission bundle (e.g. <c>SalesRep</c>), granted to users per company membership (ADR-0005).</summary>
public sealed class Role
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Stable role name, unique in the tenant.</summary>
    public required string Name { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>One permission (e.g. <c>crm.accounts.read</c>) contained in a role (table <c>core.role_permissions</c>).</summary>
public sealed class RolePermissionGrant
{
    public Guid RoleId { get; set; }

    public required string Permission { get; set; }
}

/// <summary>A role granted in one membership. Company-owned; references its membership by a composite key.</summary>
public sealed class MembershipRole : ICompanyOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid MembershipId { get; set; }

    public Guid RoleId { get; set; }
}

/// <summary>Permissions owned by Core (ADR-0005). Product permissions are declared by each product module.</summary>
public static class CorePermissions
{
    public const string AuditRead = "core.audit.read";

    public const string UsersManage = "core.users.manage";
}
