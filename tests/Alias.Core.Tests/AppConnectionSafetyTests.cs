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

    [Fact(DisplayName = "AT-M1-18 unit: a correctly provisioned alias_app snapshot has no violation")]
    public void SafeSnapshotHasNoViolation()
    {
        Assert.Empty(AppConnectionSafety.Violations(Safe));
    }

    [Theory(DisplayName = "AT-M1-18 unit: a connection role other than alias_app is a violation")]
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

    [Fact(DisplayName = "AT-M1-18 unit: a superuser connection reports role, superuser and BYPASSRLS")]
    public void SuperuserAdminConnectionReportsRoleAndSuperuser()
    {
        var violations = AppConnectionSafety.Violations(
            Safe with { CurrentUser = "postgres", SessionUser = "postgres", IsSuperuser = true, BypassesRowSecurity = true });

        var all = string.Join("\n", violations);
        Assert.Contains("current_user", all, StringComparison.Ordinal);
        Assert.Contains("superuser", all, StringComparison.Ordinal);
        Assert.Contains("BYPASSRLS", all, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-18 unit: an unsafe session setting is a violation")]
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

    [Fact(DisplayName = "AT-M1-18 unit: every preset app or alias setting is named")]
    public void EveryPresetCustomSettingIsNamed()
    {
        var violations = AppConnectionSafety.Violations(Safe with { PresetCustomSettings = ["app.company_id", "alias.tenant"] });

        var all = string.Join("\n", violations);
        Assert.Contains("app.company_id", all, StringComparison.Ordinal);
        Assert.Contains("alias.tenant", all, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-18 unit: a modify privilege on core.audit_events is a violation")]
    public void AuditModificationPrivilegeIsAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { AuditModifyPrivileges = ["UPDATE", "TRUNCATE"] }));

        Assert.Contains("core.audit_events", violation, StringComparison.Ordinal);
        Assert.Contains("UPDATE", violation, StringComparison.Ordinal);
        Assert.Contains("TRUNCATE", violation, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-18 unit: TRIGGER on core.audit_events is a violation")]
    public void AuditTriggerPrivilegeIsAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { AuditModifyPrivileges = ["TRIGGER"] }));

        Assert.Contains("TRIGGER", violation, StringComparison.Ordinal);
        Assert.Contains("core.audit_events", violation, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-18 unit: CREATE on a schema is a violation naming every schema")]
    public void SchemaCreatePrivilegeIsAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { SchemasWithCreate = ["core", "public"] }));

        Assert.Contains("CREATE", violation, StringComparison.Ordinal);
        Assert.Contains("core", violation, StringComparison.Ordinal);
        Assert.Contains("public", violation, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-18 unit: CREATE or TEMPORARY on the database is a violation")]
    [InlineData("CREATE")]
    [InlineData("TEMPORARY")]
    public void DatabasePrivilegeIsAViolation(string privilege)
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { DatabasePrivileges = [privilege] }));

        Assert.Contains(privilege, violation, StringComparison.Ordinal);
        Assert.Contains("database", violation, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-18 unit: no schema or database privilege beyond CONNECT is safe")]
    public void NoSchemaOrDatabasePrivilegeIsSafe()
    {
        Assert.Empty(AppConnectionSafety.Violations(Safe with { SchemasWithCreate = [], DatabasePrivileges = [] }));
    }

    [Theory(DisplayName = "AT-M1-18 unit: the snapshot SQL checks TRIGGER, schema CREATE and database CREATE/TEMPORARY")]
    [InlineData("('TRIGGER')")]
    [InlineData("has_schema_privilege(n.oid, 'CREATE')")]
    [InlineData("pg_catalog.pg_namespace")]
    [InlineData("information_schema")]
    [InlineData("has_database_privilege(current_database(), d.privilege)")]
    [InlineData("('TEMPORARY')")]
    public void SnapshotSqlChecksObjectCreationPrivileges(string fragment)
    {
        Assert.Contains(fragment, AppConnectionSafety.SnapshotSql, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-18 unit: a missing core.audit_events table is a violation")]
    public void MissingAuditTableIsAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { AuditTableExists = false }));

        Assert.Contains("core.audit_events", violation, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-18 unit: owning objects is a violation")]
    public void OwnedObjectsAreAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { OwnedObjectCount = 2 }));

        Assert.Contains("owner", violation, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "AT-M1-18 unit: a dangerous role attribute is a violation")]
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

    [Fact(DisplayName = "AT-M1-18 unit: membership of another role is a violation")]
    public void RoleMembershipIsAViolation()
    {
        var violation = Assert.Single(AppConnectionSafety.Violations(Safe with { MemberOf = ["alias_migrator", "pg_read_all_data"] }));

        Assert.Contains("member", violation, StringComparison.Ordinal);
        Assert.Contains("alias_migrator", violation, StringComparison.Ordinal);
        Assert.Contains("pg_read_all_data", violation, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-18 unit: no role membership is safe")]
    public void EmptyMembershipListIsSafe()
    {
        Assert.Empty(AppConnectionSafety.Violations(Safe with { MemberOf = [] }));
    }

    [Theory(DisplayName = "AT-M1-18 unit: app and alias settings in the startup options are found")]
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

    [Fact(DisplayName = "AT-M1-18 unit: the refusal names every violation and carries no connection details")]
    public void RefusalNamesEveryViolationAndCarriesNoConnectionDetails()
    {
        var violations = AppConnectionSafety.Violations(Safe with
        {
            CurrentUser = "alias_migrator",
            IsSuperuser = true,
            RowSecurity = "off",
            PresetCustomSettings = ["app.company_id"],
            AuditModifyPrivileges = ["DELETE"],
            OwnedObjectCount = 3,
            MemberOf = ["pg_read_all_data"],
            SchemasWithCreate = ["core"],
            DatabasePrivileges = ["CREATE"],
        });
        Assert.True(violations.Count >= 9, $"expected one violation per unsafe condition, got {violations.Count}");

        var exception = AppConnectionSafety.Refusal(violations);

        foreach (var violation in violations)
        {
            Assert.Contains(violation, exception.Message, StringComparison.Ordinal);
        }

        Assert.Contains("refus", exception.Message, StringComparison.OrdinalIgnoreCase);

        // The message is exactly the fixed sentence plus the violations: nothing else (connection string, host, user
        // name, password, inner driver error) can be part of it.
        Assert.Equal(
            "ALIAS host refuses to start: the runtime database connection (ConnectionStrings:AliasApp) is unsafe: "
                + string.Join("; ", violations) + ".",
            exception.Message);
        Assert.Null(exception.InnerException);
        foreach (var connectionToken in new[] { "Host=", "Server=", "Password", "Username=", "User ID", "Port=" })
        {
            Assert.DoesNotContain(connectionToken, exception.Message, StringComparison.OrdinalIgnoreCase);
        }
    }
}
