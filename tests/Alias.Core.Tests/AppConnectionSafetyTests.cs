using Alias.Core.AspNetCore.Hosting;

namespace Alias.Core.Tests;

/// <summary>
/// AT-M1-18 (host-startup part, unit level): the evaluation of the <c>alias_app</c> session snapshot names every violated
/// condition. The integration tests (HostStartupSafetyTests) produce each condition for real on PostgreSQL.
/// </summary>
public sealed class AppConnectionSafetyTests
{
    private static readonly AppConnectionSnapshot Safe = new(
        CurrentUser: "alias_app",
        SessionUser: "alias_app",
        IsSuperuser: false,
        BypassesRowSecurity: false,
        SessionReplicationRole: "origin",
        RowSecurity: "on",
        SearchPath: "\"$user\", public",
        PresetCustomSettings: [],
        AuditTableExists: true,
        AuditModifyPrivileges: [],
        OwnedObjectCount: 0);

    [Fact]
    public void SafeSnapshotHasNoViolation()
    {
        Assert.Empty(AppConnectionSafety.Violations(Safe));
    }

    [Theory]
    [InlineData("current_user")]
    [InlineData("session_user")]
    public void OtherRoleIsAViolation(string token)
    {
        var snapshot = token == "current_user"
            ? Safe with { CurrentUser = "alias_migrator" }
            : Safe with { SessionUser = "alias_migrator" };

        var violation = Assert.Single(AppConnectionSafety.Violations(snapshot));

        Assert.Contains(token, violation, StringComparison.Ordinal);
        Assert.Contains("alias_migrator", violation, StringComparison.Ordinal);
    }

    [Fact]
    public void SuperuserAdminConnectionReportsRoleAndSuperuser()
    {
        var violations = AppConnectionSafety.Violations(
            Safe with { CurrentUser = "postgres", SessionUser = "postgres", IsSuperuser = true, BypassesRowSecurity = true });

        var all = string.Join("\n", violations);
        Assert.Contains("current_user", all, StringComparison.Ordinal);
        Assert.Contains("superuser", all, StringComparison.Ordinal);
        Assert.Contains("BYPASSRLS", all, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("session_replication_role")]
    [InlineData("row_security")]
    [InlineData("search_path")]
    public void UnsafeSessionSettingIsAViolation(string token)
    {
        var snapshot = token switch
        {
            "session_replication_role" => Safe with { SessionReplicationRole = "replica" },
            "row_security" => Safe with { RowSecurity = "off" },
            _ => Safe with { SearchPath = "public, core" },
        };

        var violation = Assert.Single(AppConnectionSafety.Violations(snapshot));

        Assert.Contains(token, violation, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryPresetCustomSettingIsNamed()
    {
        var violations = AppConnectionSafety.Violations(Safe with { PresetCustomSettings = ["app.company_id", "alias.tenant"] });

        var all = string.Join("\n", violations);
        Assert.Contains("app.company_id", all, StringComparison.Ordinal);
        Assert.Contains("alias.tenant", all, StringComparison.Ordinal);
    }

    [Fact]
    public void AuditModificationPrivilegeIsAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { AuditModifyPrivileges = ["UPDATE", "TRUNCATE"] }));

        Assert.Contains("core.audit_events", violation, StringComparison.Ordinal);
        Assert.Contains("UPDATE", violation, StringComparison.Ordinal);
        Assert.Contains("TRUNCATE", violation, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingAuditTableIsAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { AuditTableExists = false }));

        Assert.Contains("core.audit_events", violation, StringComparison.Ordinal);
    }

    [Fact]
    public void OwnedObjectsAreAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { OwnedObjectCount = 2 }));

        Assert.Contains("owner", violation, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CREATEROLE")]
    [InlineData("CREATEDB")]
    [InlineData("REPLICATION")]
    [InlineData("BYPASSRLS")]
    public void DangerousRoleAttributeIsAViolation(string attribute)
    {
        var snapshot = attribute switch
        {
            "CREATEROLE" => Safe with { CanCreateRole = true },
            "CREATEDB" => Safe with { CanCreateDatabase = true },
            "REPLICATION" => Safe with { IsReplication = true },
            _ => Safe with { BypassesRowSecurity = true },
        };

        var violation = Assert.Single(AppConnectionSafety.Violations(snapshot));

        Assert.Contains(attribute, violation, StringComparison.Ordinal);
    }

    [Fact]
    public void RoleMembershipIsAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { MemberOf = ["alias_migrator", "pg_read_all_data"] }));

        Assert.Contains("member", violation, StringComparison.Ordinal);
        Assert.Contains("alias_migrator", violation, StringComparison.Ordinal);
        Assert.Contains("pg_read_all_data", violation, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyMembershipListIsSafe()
    {
        Assert.Empty(AppConnectionSafety.Violations(Safe with { MemberOf = [] }));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("-c statement_timeout=0", "")]
    [InlineData("-c app.company_id=019ad000-0000-7000-8000-00000000a71a", "app.company_id")]
    [InlineData("-cApp.Custom=1 --alias.tenant=x -c work_mem=4MB", "app.custom,alias.tenant")]
    [InlineData("  -c   alias.x=1   -c app.y=  ", "alias.x,app.y")]
    public void StartupOptionSettingsAreFound(string? options, string expected)
    {
        Assert.Equal(expected, string.Join(",", AppConnectionSafety.OptionSettingNames(options)));
    }

    [Fact]
    public void ExceptionNamesEveryViolationAndNoConnectionDetails()
    {
        var exception = AppConnectionSafety.Refusal(["first problem", "second problem"]);

        Assert.Contains("first problem", exception.Message, StringComparison.Ordinal);
        Assert.Contains("second problem", exception.Message, StringComparison.Ordinal);
        Assert.Contains("refus", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
