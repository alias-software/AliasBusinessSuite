using Npgsql;

namespace Alias.Core.AspNetCore.Persistence.Database;

/// <summary>
/// Idempotent deploy-time step (ADR-0006), run on a <b>superuser</b> administrator connection to the product database
/// before the first migration and again for password rotation. Requires <b>PostgreSQL 15 or later</b> (parameter
/// privileges, <c>pg_parameter_acl</c>; tested on 18.6).
/// <para><b>Invariant (review round 3, R3-01): the admin connection reads only <c>pg_catalog</c> objects and calls only
/// <c>pg_catalog</c> functions</b> — never a table, view or function in the module schemas or any other schema a less
/// privileged role controls, because a migrator-owned view or function would run its code with superuser rights. The
/// <c>search_path</c> is pinned to <c>pg_catalog, pg_temp</c> (startup parameter and first statement), and provisioning
/// fails (<c>AL013</c>) if an enabled event trigger runs a function owned by a non-superuser; on PostgreSQL 17+ the
/// session also starts with <c>event_triggers=off</c>, so no event trigger runs on it at all.</para>
/// Serialised <b>per database</b> with a transaction-level
/// advisory lock (advisory locks are database-local, while the roles are cluster-global: concurrent provisioning of two
/// databases of one cluster is not serialised and may fail, e.g. with a duplicate-role error; rerun it).
/// First it fails (<c>AL012</c>) if a database-wide or all-roles setting (<c>ALTER DATABASE … SET</c>,
/// <c>ALTER ROLE ALL [IN DATABASE …] SET</c>) could change trigger, search-path, row-security or ALIAS session behaviour
/// (<c>session_replication_role</c>, <c>search_path</c>, <c>row_security</c>, <c>app.*</c>, <c>alias.*</c>; names
/// compared case-insensitively), or if the server-level <c>session_replication_role</c> is not <c>origin</c> (an applied
/// entry in the configuration files incl. <c>ALTER SYSTEM</c>, or this administrator's <c>reset_val</c>); and (<c>AL013</c>) if PUBLIC holds any privilege on a configuration
/// parameter. Then, for each role of <see cref="DatabaseRoles"/>, it:
/// <list type="bullet">
/// <item>creates the role if missing; on every run (re)applies the attributes <c>LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE
/// NOREPLICATION NOBYPASSRLS NOINHERIT</c> (an elevated pre-existing role is reset; needs superuser);</item>
/// <item>removes per-role configuration (<c>ALTER ROLE … RESET ALL</c>, globally and <c>IN DATABASE</c> this database) and
/// fails (<c>AL012</c>) if any role setting remains for this database or globally;</item>
/// <item>fails (<c>AL010</c>) if the role is a member of another role <b>or</b> another role is a member of it;</item>
/// <item>fails (<c>AL011</c>) on unexpected ownership: <c>alias_app</c>/<c>alias_audit_reader</c> must own nothing in the
/// cluster (any ownership dependency in <c>pg_shdepend</c>); <c>alias_migrator</c> may own, in this database, only the
/// module schemas <c>core</c>, <c>connect</c>, <c>crm</c> and the relations, functions and types inside them (plus their
/// TOAST tables in <c>pg_toast</c>), and nothing shared (databases, tablespaces) or of any other kind;</item>
/// <item>fails (<c>AL013</c>) on unexpected privileges <i>held</i> by the role: any privilege on a configuration parameter
/// (<c>GRANT SET / ALTER SYSTEM ON PARAMETER</c>, e.g. <c>session_replication_role</c>, which would let it disable
/// triggers); on any database more than <c>CONNECT</c> (<c>CONNECT, CREATE</c> for the migrator) or any grant option; in this database, any
/// grant (<c>pg_shdepend</c> ACL dependency) other than on the module schemas and the relations, functions and types inside
/// them, so grants on catalog functions, other schemas, large objects, languages, foreign servers or default privileges of
/// other roles fail; any shared-object grant other than on databases (e.g. tablespaces); and for <c>alias_migrator</c>,
/// default privileges (<c>pg_default_acl</c>) outside <see cref="RequiredMigratorDefaultAcls"/> (the S-05 global
/// <c>REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC</c>, which must be present once the migrator owns schema <c>core</c>) and
/// <see cref="AllowedMigratorDefaultAcls"/> (rows of later migrations: permitted, not required) — catalog check, no
/// history-table read;</item>
/// <item>sets the password from a SCRAM-SHA-256 verifier computed client-side.</item>
/// </list>
/// Finally it revokes database privileges from PUBLIC and lets only the migrator create schemas. Schema and table grants
/// live in the migrations. SQLSTATEs: <c>AL010</c> memberships, <c>AL011</c> ownership, <c>AL012</c> settings,
/// <c>AL013</c> held privileges. Not covered: settings, ownership and grants of these cluster-global roles <i>in other
/// databases</i>; extra grants <i>inside</i> the module schemas (the grant matrix is the migrations' responsibility, checked
/// by the integration tests).
/// </summary>
public static class DatabaseRoleProvisioner
{
    private const string PinSearchPathSql = "SET LOCAL search_path = pg_catalog, pg_temp";

    // Serialises concurrent provisioning of the same database (concurrent deploys). Database-local only: provisioning of
    // two databases of one cluster is not serialised, although the roles are cluster-global.
    private const string LockSql = "SELECT pg_advisory_xact_lock(hashtext('alias.provision-roles'))";

    // Literal SQL only (no string building): values travel as parameters into transaction-local settings,
    // and the DO block quotes them with format('%L').
    private const string StageVerifiersSql =
        "SELECT set_config('alias.provision.migrator', @migrator, true), " +
        "set_config('alias.provision.app', @app, true), " +
        "set_config('alias.provision.audit_reader', @audit_reader, true), " +
        "set_config('alias.provision.acl_required', @acl_required::text, true), " +
        "set_config('alias.provision.acl_allowed', @acl_allowed::text, true)";

    /// <summary>
    /// Default privileges <c>alias_migrator</c> must have once it owns schema <c>core</c>, as
    /// <c>'&lt;schema or -&gt; &lt;object type&gt; &lt;acl&gt;'</c>: migration <c>RevokeDefaultFunctionExecute</c> (S-05,
    /// global, functions, PUBLIC EXECUTE removed). Change only together with a migration (T02 handover, "New migration").
    /// </summary>
    internal static readonly string[] RequiredMigratorDefaultAcls = { "- f {alias_migrator=X/alias_migrator}" };

    /// <summary>
    /// Default-privilege rows a migration added after the baseline: permitted, never required (deploy order is
    /// provision-roles, then migrate). Add the new row here in the same change as the migration that creates it.
    /// </summary>
    internal static readonly string[] AllowedMigratorDefaultAcls = Array.Empty<string>();

    // PostgreSQL 17+: no event trigger (login, ddl_command_*) runs on the superuser session (review round 4, R4-01).
    private const string EventTriggersOffOption = "-c event_triggers=off";

    // SQLSTATE of "unrecognized configuration parameter" (event_triggers does not exist before PostgreSQL 17).
    private const string UndefinedObject = "42704";

    internal const string ProvisionSql = """
        DO $provision$
        DECLARE
            role_name text;
            role_oid oid;
            db_oid oid := (SELECT oid FROM pg_database WHERE datname = current_database());
            module_schemas text[] := ARRAY['core', 'connect', 'crm'];
            allowed_schemas text[] := ARRAY['core', 'connect', 'crm', 'pg_toast'];
            -- pg_default_acl rows of alias_migrator as '<schema or -> <object type> <acl>', staged from
            -- DatabaseRoleProvisioner.RequiredMigratorDefaultAcls / AllowedMigratorDefaultAcls (review round 4, R4-1).
            required_migrator_default_acls text[] := current_setting('alias.provision.acl_required')::text[];
            allowed_migrator_default_acls text[] := current_setting('alias.provision.acl_allowed')::text[];
        BEGIN
            -- Invariant: this block reads only pg_catalog objects and calls only pg_catalog functions (search_path is
            -- pinned by ProvisionAsync). It never reads or calls anything in the migrator-owned module schemas.

            -- The only database-local DDL below (REVOKE ... ON SCHEMA public) fires event triggers; refuse any whose
            -- function a non-superuser could redefine.
            IF EXISTS (SELECT 1 FROM pg_event_trigger e JOIN pg_proc p ON p.oid = e.evtfoid JOIN pg_roles r ON r.oid = p.proowner
                       WHERE e.evtenabled <> 'D' AND NOT r.rolsuper) THEN
                RAISE EXCEPTION 'an enabled event trigger runs a function owned by a non-superuser; it would run with superuser rights during provisioning'
                    USING ERRCODE = 'AL013';
            END IF;

            -- setrole = 0: ALTER DATABASE ... SET (setdatabase = this database), ALTER ROLE ALL SET (setdatabase = 0) and
            -- ALTER ROLE ALL IN DATABASE ... SET. Custom names keep the case they were quoted with, hence lower().
            IF EXISTS (
                SELECT 1 FROM pg_db_role_setting s, unnest(s.setconfig) AS c(setting)
                WHERE s.setrole = 0 AND s.setdatabase IN (0, db_oid)
                  AND (lower(c.setting) LIKE 'session\_replication\_role=%' OR lower(c.setting) LIKE 'search\_path=%'
                       OR lower(c.setting) LIKE 'row\_security=%' OR lower(c.setting) LIKE 'app.%'
                       OR lower(c.setting) LIKE 'alias.%')) THEN
                RAISE EXCEPTION 'database % or ALTER ROLE ALL has settings that change trigger, search_path, row security or ALIAS session behaviour; remove them (ALTER DATABASE / ALTER ROLE ALL ... RESET)', current_database()
                    USING ERRCODE = 'AL012';
            END IF;

            -- Server-level value: the configuration files (postgresql.conf, ALTER SYSTEM's postgresql.auto.conf, also
            -- before a reload) and the value a new session of this administrator starts with (command line, role
            -- settings, connection options). The runtime session itself is asserted by the host (T03 follow-up).
            IF EXISTS (SELECT 1 FROM pg_file_settings
                       WHERE lower(name) = 'session_replication_role' AND applied AND lower(setting) <> 'origin')
               OR (SELECT reset_val FROM pg_settings WHERE name = 'session_replication_role') <> 'origin' THEN
                RAISE EXCEPTION 'session_replication_role defaults to a value other than origin; ordinary triggers would not fire'
                    USING ERRCODE = 'AL012';
            END IF;

            IF EXISTS (SELECT 1 FROM pg_parameter_acl p, aclexplode(p.paracl) a WHERE a.grantee = 0) THEN
                RAISE EXCEPTION 'PUBLIC holds privileges on configuration parameters (GRANT ... ON PARAMETER ... TO PUBLIC); revoke them'
                    USING ERRCODE = 'AL013';
            END IF;

            FOREACH role_name IN ARRAY ARRAY['alias_migrator', 'alias_app', 'alias_audit_reader'] LOOP
                SELECT oid INTO role_oid FROM pg_roles WHERE rolname = role_name;
                IF NOT FOUND THEN
                    EXECUTE format('CREATE ROLE %I', role_name);
                    SELECT oid INTO role_oid FROM pg_roles WHERE rolname = role_name;
                END IF;

                EXECUTE format(
                    'ALTER ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS NOINHERIT',
                    role_name);
                EXECUTE format('ALTER ROLE %I RESET ALL', role_name);
                EXECUTE format('ALTER ROLE %I IN DATABASE %I RESET ALL', role_name, current_database());
                IF EXISTS (SELECT 1 FROM pg_db_role_setting WHERE setrole = role_oid AND setdatabase IN (0, db_oid)) THEN
                    RAISE EXCEPTION 'role % still has configuration settings', role_name
                        USING ERRCODE = 'AL012';
                END IF;

                IF EXISTS (SELECT 1 FROM pg_auth_members WHERE member = role_oid OR roleid = role_oid) THEN
                    RAISE EXCEPTION 'role % has role memberships (as member or as granted role); ALIAS roles must not share privileges', role_name
                        USING ERRCODE = 'AL010';
                END IF;

                IF role_name <> 'alias_migrator' THEN
                    IF EXISTS (SELECT 1 FROM pg_shdepend WHERE refclassid = 'pg_authid'::regclass AND refobjid = role_oid AND deptype = 'o') THEN
                        RAISE EXCEPTION 'role % owns database objects; it must own nothing', role_name
                            USING ERRCODE = 'AL011';
                    END IF;
                ELSIF EXISTS (SELECT 1 FROM pg_shdepend d
                              WHERE d.refclassid = 'pg_authid'::regclass AND d.refobjid = role_oid AND d.deptype = 'o'
                                AND (d.dbid = 0 OR (d.dbid = db_oid AND d.classid NOT IN (
                                    'pg_namespace'::regclass, 'pg_class'::regclass, 'pg_proc'::regclass, 'pg_type'::regclass,
                                    'pg_default_acl'::regclass))))
                   OR EXISTS (SELECT 1 FROM pg_namespace WHERE nspowner = role_oid AND nspname <> ALL (module_schemas))
                   OR EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                              WHERE c.relowner = role_oid AND n.nspname <> ALL (allowed_schemas))
                   OR EXISTS (SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                              WHERE p.proowner = role_oid AND n.nspname <> ALL (module_schemas))
                   OR EXISTS (SELECT 1 FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
                              WHERE t.typowner = role_oid AND n.nspname <> ALL (allowed_schemas)) THEN
                    RAISE EXCEPTION 'role % owns objects outside the module schemas', role_name
                        USING ERRCODE = 'AL011';
                END IF;

                -- Privileges held by the role (review round 2, N-01). Fail closed: an operator revokes them deliberately.
                IF has_parameter_privilege(role_oid, 'session_replication_role', 'SET')
                   OR has_parameter_privilege(role_oid, 'session_replication_role', 'ALTER SYSTEM')
                   OR EXISTS (SELECT 1 FROM pg_parameter_acl p, aclexplode(p.paracl) a WHERE a.grantee = role_oid) THEN
                    RAISE EXCEPTION 'role % holds privileges on configuration parameters (GRANT SET / ALTER SYSTEM ON PARAMETER); revoke them', role_name
                        USING ERRCODE = 'AL013';
                END IF;

                IF EXISTS (SELECT 1 FROM pg_database d, aclexplode(d.datacl) a
                           WHERE a.grantee = role_oid
                             AND (a.is_grantable
                                  OR a.privilege_type <> ALL (CASE WHEN role_name = 'alias_migrator'
                                                                   THEN ARRAY['CONNECT', 'CREATE'] ELSE ARRAY['CONNECT'] END))) THEN
                    RAISE EXCEPTION 'role % holds database privileges beyond CONNECT (migrator: CONNECT, CREATE) or a grant option; revoke them', role_name
                        USING ERRCODE = 'AL013';
                END IF;

                IF EXISTS (
                    SELECT 1 FROM pg_shdepend d
                    WHERE d.refclassid = 'pg_authid'::regclass AND d.refobjid = role_oid AND d.deptype = 'a'
                      AND ((d.dbid = 0 AND d.classid <> 'pg_database'::regclass)
                           OR (d.dbid = db_oid AND NOT (
                                  (d.classid = 'pg_namespace'::regclass
                                   AND EXISTS (SELECT 1 FROM pg_namespace n WHERE n.oid = d.objid AND n.nspname = ANY (module_schemas)))
                               OR (d.classid = 'pg_class'::regclass
                                   AND EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                                               WHERE c.oid = d.objid AND n.nspname = ANY (module_schemas)))
                               OR (d.classid = 'pg_proc'::regclass
                                   AND EXISTS (SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                                               WHERE p.oid = d.objid AND n.nspname = ANY (module_schemas)))
                               OR (d.classid = 'pg_type'::regclass
                                   AND EXISTS (SELECT 1 FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
                                               WHERE t.oid = d.objid AND n.nspname = ANY (module_schemas))))))) THEN
                    RAISE EXCEPTION 'role % holds privileges outside the module schemas (grants on other objects, default privileges of other roles, tablespaces ...); revoke them', role_name
                        USING ERRCODE = 'AL013';
                END IF;

                -- Default privileges of the migrator: every row must be in the allowed set (required baseline plus rows
                -- later migrations may add). Before the first migration (no schema core yet) none exist; once core exists
                -- the required baseline must be present, so reverting S-05 fails, while a row added by a newer migration
                -- is permitted but not required, because an existing database is provisioned before it is migrated.
                -- Catalog-only (review rounds 3 and 4, R3-01 / R4-1).
                IF role_name = 'alias_migrator' THEN
                    IF EXISTS (
                        SELECT 1 FROM pg_default_acl d LEFT JOIN pg_namespace n ON n.oid = d.defaclnamespace
                        WHERE d.defaclrole = role_oid
                          AND coalesce(n.nspname::text, '-') || ' ' || d.defaclobjtype::text || ' ' || d.defaclacl::text
                              <> ALL (allowed_migrator_default_acls)) THEN
                        RAISE EXCEPTION 'role % has unexpected default privileges (ALTER DEFAULT PRIVILEGES FOR ROLE %); allowed only %', role_name, role_name, allowed_migrator_default_acls
                            USING ERRCODE = 'AL013';
                    END IF;

                    IF EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'core' AND nspowner = role_oid)
                       AND EXISTS (
                           SELECT 1 FROM unnest(required_migrator_default_acls) AS e(acl)
                           WHERE NOT EXISTS (
                               SELECT 1 FROM pg_default_acl d LEFT JOIN pg_namespace n ON n.oid = d.defaclnamespace
                               WHERE d.defaclrole = role_oid
                                 AND coalesce(n.nspname::text, '-') || ' ' || d.defaclobjtype::text || ' ' || d.defaclacl::text = e.acl)) THEN
                        RAISE EXCEPTION 'role % lacks required default privileges % (migration RevokeDefaultFunctionExecute reverted, or migrations incomplete: run db migrate)', role_name, required_migrator_default_acls
                            USING ERRCODE = 'AL013';
                    END IF;
                END IF;
            END LOOP;

            EXECUTE format('ALTER ROLE alias_migrator PASSWORD %L', current_setting('alias.provision.migrator'));
            EXECUTE format('ALTER ROLE alias_app PASSWORD %L', current_setting('alias.provision.app'));
            EXECUTE format('ALTER ROLE alias_audit_reader PASSWORD %L', current_setting('alias.provision.audit_reader'));

            EXECUTE format('REVOKE ALL ON DATABASE %I FROM PUBLIC', current_database());
            EXECUTE format('GRANT CONNECT, CREATE ON DATABASE %I TO alias_migrator', current_database());
            EXECUTE format('GRANT CONNECT ON DATABASE %I TO alias_app, alias_audit_reader', current_database());
            REVOKE CREATE ON SCHEMA public FROM PUBLIC;
        END
        $provision$
        """;

    public static Task ProvisionAsync(string adminConnectionString, DatabaseRolePasswords passwords, CancellationToken cancellationToken) =>
        ProvisionAsync(adminConnectionString, passwords, Array.Empty<string>(), cancellationToken);

    /// <param name="adminConnectionString">Superuser connection to the product database.</param>
    /// <param name="passwords">Role passwords.</param>
    /// <param name="additionalAllowedMigratorDefaultAcls">Tests only: extra permitted default-privilege rows.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    internal static async Task ProvisionAsync(
        string adminConnectionString,
        DatabaseRolePasswords passwords,
        IReadOnlyCollection<string> additionalAllowedMigratorDefaultAcls,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(passwords);
        ArgumentNullException.ThrowIfNull(additionalAllowedMigratorDefaultAcls);
        var verifiers = (
            Migrator: ScramSha256Verifier.Create(passwords.Migrator),
            App: ScramSha256Verifier.Create(passwords.App),
            AuditReader: ScramSha256Verifier.Create(passwords.AuditReader));
        var allowedAcls = RequiredMigratorDefaultAcls.Concat(AllowedMigratorDefaultAcls).Concat(additionalAllowedMigratorDefaultAcls).ToArray();

        await using var connection = await OpenAdminConnectionAsync(adminConnectionString, cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var pin = new NpgsqlCommand(PinSearchPathSql, connection, transaction))
        {
            await pin.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var serialise = new NpgsqlCommand(LockSql, connection, transaction))
        {
            await serialise.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var stage = new NpgsqlCommand(StageVerifiersSql, connection, transaction))
        {
            stage.Parameters.AddWithValue("migrator", verifiers.Migrator);
            stage.Parameters.AddWithValue("app", verifiers.App);
            stage.Parameters.AddWithValue("audit_reader", verifiers.AuditReader);
            stage.Parameters.AddWithValue("acl_required", RequiredMigratorDefaultAcls);
            stage.Parameters.AddWithValue("acl_allowed", allowedAcls);
            await stage.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var provision = new NpgsqlCommand(ProvisionSql, connection, transaction))
        {
            await provision.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens the superuser connection with a pinned <c>search_path</c> (startup parameter, so it already applies to
    /// Npgsql's own catalog queries; review round 3, R3-01) and, on PostgreSQL 17+, <c>event_triggers=off</c> appended to
    /// the caller's <c>Options</c> (honoured by login triggers too; review round 4, R4-01). Before 17 the parameter does
    /// not exist and the server rejects the startup packet with 42704; only then is the connection retried without it,
    /// and that retry is accepted only if the server really is older than 17 (fail-safe: a 17+ server never runs without
    /// it). Before 17 there are no login triggers, and the AL013 check runs before the only DDL that could fire one.
    /// </summary>
    private static async Task<NpgsqlConnection> OpenAdminConnectionAsync(string adminConnectionString, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(adminConnectionString) { SearchPath = "pg_catalog, pg_temp" };
        var callerOptions = builder.Options;
        builder.Options = string.IsNullOrWhiteSpace(callerOptions) ? EventTriggersOffOption : callerOptions + " " + EventTriggersOffOption;

        var connection = new NpgsqlConnection(builder.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch (PostgresException exception) when (exception.SqlState == UndefinedObject)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        builder.Options = callerOptions;
        var fallback = new NpgsqlConnection(builder.ConnectionString);
        try
        {
            await fallback.OpenAsync(cancellationToken).ConfigureAwait(false);
            if (fallback.PostgreSqlVersion.Major >= 17)
            {
                throw new InvalidOperationException("PostgreSQL 17+ rejected event_triggers=off; refusing to provision with event triggers enabled.");
            }

            return fallback;
        }
        catch
        {
            await fallback.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
