using Alias.Core.AspNetCore.Persistence.Database;
using Npgsql;

namespace Alias.Core.AspNetCore.Hosting;

/// <summary>
/// What the product host's runtime connection looks like from inside PostgreSQL (read once at startup by
/// <see cref="AppConnectionSafety.ReadSnapshotAsync"/>).
/// </summary>
internal sealed record AppConnectionSnapshot(
    string CurrentUser,
    string SessionUser,
    bool IsSuperuser,
    bool BypassesRowSecurity,
    string SessionReplicationRole,
    string RowSecurity,
    string SearchPath,
    IReadOnlyList<string> PresetCustomSettings,
    bool AuditTableExists,
    IReadOnlyList<string> AuditModifyPrivileges,
    long OwnedObjectCount,
    bool CanCreateRole = false,
    bool CanCreateDatabase = false,
    bool IsReplication = false,
    IReadOnlyList<string>? MemberOf = null,
    IReadOnlyList<string>? SchemasWithCreate = null,
    IReadOnlyList<string>? DatabasePrivileges = null,
    IReadOnlyList<string>? ReplicationRoleParameterPrivileges = null);

/// <summary>
/// Host-startup safety assertions on the runtime connection (AT-M1-18, ADR-0006, T02 follow-up): the host runs as
/// <c>alias_app</c> only — not the migrator/owner, not a superuser, no preset session settings that would weaken the
/// database guards (<c>session_replication_role</c> disables the company-id and audit triggers, <c>row_security</c>,
/// <c>search_path</c>, <c>app.*</c>/<c>alias.*</c> context values), no way to modify <c>core.audit_events</c> (UPDATE,
/// DELETE, TRUNCATE, TRIGGER) and no way to create objects (CREATE on any non-system schema, CREATE or TEMPORARY on the
/// database). Every violation is reported; messages never contain the connection string.
/// </summary>
internal static class AppConnectionSafety
{
    /// <summary>The PostgreSQL default, which the provisioner keeps (no role or database override).</summary>
    public const string ExpectedSearchPath = "\"$user\", public";

    /// <summary>
    /// One round trip, literal SQL (no values interpolated). Custom settings (<c>app.*</c>, <c>alias.*</c>) are found in
    /// <c>pg_db_role_setting</c> (role-, database- and role-in-database-level <c>SET</c>, any name) and, for the names
    /// ALIAS uses, in the live session; startup options of the connection string / <c>PGOPTIONS</c> are checked on the
    /// client (<see cref="OptionSettingNames"/>). PostgreSQL hides custom placeholders from <c>pg_settings</c>, and
    /// configuration-file values (<c>pg_file_settings</c>) are not readable by the runtime role: those stay a deployment
    /// check. Audit modification: UPDATE at table or column level (<c>has_any_column_privilege</c>), DELETE, TRUNCATE and
    /// TRIGGER (a trigger created by the role could rewrite or drop audit rows). Object creation: CREATE on every schema of
    /// <c>pg_namespace</c> except <c>pg_*</c> (catalog, toast, temporary) and <c>information_schema</c> — today core,
    /// connect, crm and public — and CREATE / TEMPORARY on the current database. TEMPORARY is refused too (review round 3
    /// decision): the provisioner revokes all database privileges from PUBLIC and grants the runtime role CONNECT only, so
    /// TEMPORARY can only come from drift, and a temporary table is searched before <c>search_path</c> for relation names
    /// (shadowing risk for any unqualified name). Parameter privileges (T03 review R3-1): SET or ALTER SYSTEM on
    /// <c>session_replication_role</c> (<c>has_parameter_privilege</c>, PostgreSQL 15+) would let the role switch to replica
    /// mode, in which the audit and company-id triggers do not fire. Owned objects come from <c>pg_shdepend</c> (deptype
    /// <c>o</c>) in this database and on shared objects; role memberships from <c>pg_auth_members</c>.
    /// </summary>
    internal const string SnapshotSql =
        """
        SELECT current_user::text,
               session_user::text,
               r.rolsuper,
               r.rolbypassrls,
               current_setting('session_replication_role'),
               current_setting('row_security'),
               current_setting('search_path'),
               ARRAY(
                   SELECT DISTINCT lower(split_part(cfg, '=', 1))
                   FROM pg_catalog.pg_db_role_setting s, unnest(s.setconfig) AS cfg
                   WHERE s.setrole IN (0, r.oid)
                     AND s.setdatabase IN (0, (SELECT d.oid FROM pg_catalog.pg_database d WHERE d.datname = current_database()))
                     AND (lower(cfg) LIKE 'app.%' OR lower(cfg) LIKE 'alias.%')
                   UNION
                   SELECT n.name
                   FROM (VALUES ('app.company_id'), ('app.audit_tenant_events')) AS n(name)
                   WHERE coalesce(current_setting(n.name, true), '') <> ''
                   ORDER BY 1),
               to_regclass('core.audit_events') IS NOT NULL,
               ARRAY(
                   SELECT p.privilege
                   FROM (VALUES ('UPDATE'), ('DELETE'), ('TRUNCATE'), ('TRIGGER')) AS p(privilege)
                   WHERE to_regclass('core.audit_events') IS NOT NULL
                     AND CASE p.privilege
                             WHEN 'UPDATE' THEN has_any_column_privilege('core.audit_events', 'UPDATE')
                             ELSE has_table_privilege('core.audit_events', p.privilege)
                         END),
               (SELECT count(*)
                FROM pg_catalog.pg_shdepend dep
                WHERE dep.refclassid = 'pg_catalog.pg_authid'::regclass
                  AND dep.refobjid = r.oid
                  AND dep.deptype = 'o'
                  AND dep.dbid IN (0, (SELECT d.oid FROM pg_catalog.pg_database d WHERE d.datname = current_database()))),
               r.rolcreaterole,
               r.rolcreatedb,
               r.rolreplication,
               ARRAY(
                   SELECT g.rolname::text
                   FROM pg_catalog.pg_auth_members m
                   JOIN pg_catalog.pg_roles g ON g.oid = m.roleid
                   WHERE m.member = r.oid
                   ORDER BY 1),
               ARRAY(
                   SELECT n.nspname::text
                   FROM pg_catalog.pg_namespace n
                   WHERE NOT starts_with(n.nspname, 'pg_')
                     AND n.nspname <> 'information_schema'
                     AND has_schema_privilege(n.oid, 'CREATE')
                   ORDER BY 1),
               ARRAY(
                   SELECT d.privilege
                   FROM (VALUES ('CREATE'), ('TEMPORARY')) AS d(privilege)
                   WHERE has_database_privilege(current_database(), d.privilege)),
               ARRAY(
                   SELECT p.privilege
                   FROM (VALUES ('SET'), ('ALTER SYSTEM')) AS p(privilege)
                   WHERE has_parameter_privilege(current_user, 'session_replication_role', p.privilege))
        FROM pg_catalog.pg_roles r
        WHERE r.rolname = current_user
        """;

    public static IReadOnlyList<string> Violations(AppConnectionSnapshot snapshot, string expectedRole = DatabaseRoles.App)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var violations = new List<string>();
        if (!string.Equals(snapshot.CurrentUser, expectedRole, StringComparison.Ordinal))
        {
            violations.Add($"current_user is '{snapshot.CurrentUser}', expected '{expectedRole}' (never the migrator, owner or an administrator)");
        }

        if (!string.Equals(snapshot.SessionUser, expectedRole, StringComparison.Ordinal))
        {
            violations.Add($"session_user is '{snapshot.SessionUser}', expected '{expectedRole}'");
        }

        if (snapshot.IsSuperuser)
        {
            violations.Add($"role '{snapshot.CurrentUser}' is a superuser");
        }

        if (snapshot.BypassesRowSecurity)
        {
            violations.Add($"role '{snapshot.CurrentUser}' has BYPASSRLS");
        }

        foreach (var (granted, attribute) in new[]
        {
            (snapshot.CanCreateRole, "CREATEROLE"),
            (snapshot.CanCreateDatabase, "CREATEDB"),
            (snapshot.IsReplication, "REPLICATION"),
        })
        {
            if (granted)
            {
                violations.Add($"role '{snapshot.CurrentUser}' has {attribute}");
            }
        }

        if (snapshot.MemberOf is { Count: > 0 } memberOf)
        {
            violations.Add(
                $"role '{snapshot.CurrentUser}' is a member of {string.Join(", ", memberOf)} (the runtime role must hold its "
                + "privileges directly, never through role membership)");
        }

        if (!string.Equals(snapshot.SessionReplicationRole, "origin", StringComparison.Ordinal))
        {
            violations.Add($"session_replication_role is '{snapshot.SessionReplicationRole}', expected 'origin' (triggers would not fire)");
        }

        if (!string.Equals(snapshot.RowSecurity, "on", StringComparison.Ordinal))
        {
            violations.Add($"row_security is '{snapshot.RowSecurity}', expected 'on'");
        }

        if (!string.Equals(snapshot.SearchPath, ExpectedSearchPath, StringComparison.Ordinal))
        {
            violations.Add($"search_path is '{snapshot.SearchPath}', expected '{ExpectedSearchPath}'");
        }

        if (snapshot.PresetCustomSettings.Count > 0)
        {
            violations.Add(
                $"preset session settings {string.Join(", ", snapshot.PresetCustomSettings)} (app.* and alias.* are set by the "
                + "application per transaction only)");
        }

        if (!snapshot.AuditTableExists)
        {
            violations.Add("core.audit_events does not exist (database not migrated?)");
        }
        else if (snapshot.AuditModifyPrivileges.Count > 0)
        {
            violations.Add(
                $"role '{snapshot.CurrentUser}' has {string.Join(", ", snapshot.AuditModifyPrivileges)} on core.audit_events "
                + "(audit is append-only: INSERT only)");
        }

        if (snapshot.OwnedObjectCount > 0)
        {
            violations.Add($"role '{snapshot.CurrentUser}' is the owner of {snapshot.OwnedObjectCount} database object(s)");
        }

        if (snapshot.SchemasWithCreate is { Count: > 0 } schemas)
        {
            violations.Add(
                $"role '{snapshot.CurrentUser}' has CREATE on schema {string.Join(", ", schemas)} (the runtime role never "
                + "creates objects)");
        }

        if (snapshot.DatabasePrivileges is { Count: > 0 } databasePrivileges)
        {
            violations.Add(
                $"role '{snapshot.CurrentUser}' has {string.Join(", ", databasePrivileges)} on the database (the runtime role "
                + "holds CONNECT only)");
        }

        if (snapshot.ReplicationRoleParameterPrivileges is { Count: > 0 } parameterPrivileges)
        {
            violations.Add(
                $"role '{snapshot.CurrentUser}' has {string.Join(", ", parameterPrivileges)} on parameter session_replication_role "
                + "(replica mode would switch off the audit and company-id triggers)");
        }

        return violations;
    }

    /// <summary>The startup failure: names every violation (and never the connection string or a password).</summary>
    public static InvalidOperationException Refusal(IReadOnlyList<string> violations)
    {
        ArgumentNullException.ThrowIfNull(violations);
        return new InvalidOperationException(
            "ALIAS host refuses to start: the runtime database connection (ConnectionStrings:AliasApp) is unsafe: "
            + string.Join("; ", violations) + ".");
    }

    /// <summary>
    /// <c>app.*</c> / <c>alias.*</c> names set by libpq-style startup options (<c>-c name=value</c>, <c>-cname=value</c>,
    /// <c>--name=value</c>), lower-cased. PostgreSQL does not list such custom placeholders in <c>pg_settings</c>.
    /// </summary>
    internal static IReadOnlyList<string> OptionSettingNames(string? options)
    {
        if (string.IsNullOrWhiteSpace(options))
        {
            return [];
        }

        var names = new List<string>();
        var tokens = options.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            string? assignment = null;
            if (token == "-c" && i + 1 < tokens.Length)
            {
                assignment = tokens[++i];
            }
            else if (token.StartsWith("-c", StringComparison.Ordinal))
            {
                assignment = token[2..];
            }
            else if (token.StartsWith("--", StringComparison.Ordinal))
            {
                assignment = token[2..];
            }

            var name = assignment?.Split('=', 2)[0].Trim().ToLowerInvariant();
            if (name is not null && (name.StartsWith("app.", StringComparison.Ordinal) || name.StartsWith("alias.", StringComparison.Ordinal)))
            {
                names.Add(name);
            }
        }

        return names;
    }

    public static async Task<AppConnectionSnapshot> ReadSnapshotAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(SnapshotSql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            throw Refusal(["the connection role was not found in pg_roles"]);
        }

        var preset = reader.GetFieldValue<string[]>(7)
            .Concat(OptionSettingNames(new NpgsqlConnectionStringBuilder(connectionString).Options))
            .Concat(OptionSettingNames(Environment.GetEnvironmentVariable("PGOPTIONS")))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        return new AppConnectionSnapshot(
            CurrentUser: reader.GetString(0),
            SessionUser: reader.GetString(1),
            IsSuperuser: reader.GetBoolean(2),
            BypassesRowSecurity: reader.GetBoolean(3),
            SessionReplicationRole: reader.GetString(4),
            RowSecurity: reader.GetString(5),
            SearchPath: reader.GetString(6),
            PresetCustomSettings: preset,
            AuditTableExists: reader.GetBoolean(8),
            AuditModifyPrivileges: reader.GetFieldValue<string[]>(9),
            OwnedObjectCount: reader.GetInt64(10),
            CanCreateRole: reader.GetBoolean(11),
            CanCreateDatabase: reader.GetBoolean(12),
            IsReplication: reader.GetBoolean(13),
            MemberOf: reader.GetFieldValue<string[]>(14),
            SchemasWithCreate: reader.GetFieldValue<string[]>(15),
            DatabasePrivileges: reader.GetFieldValue<string[]>(16),
            ReplicationRoleParameterPrivileges: reader.GetFieldValue<string[]>(17));
    }
}
