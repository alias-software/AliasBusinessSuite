using Npgsql;

namespace Alias.Core.AspNetCore.Persistence.Database;

/// <summary>
/// Idempotent deploy-time step (ADR-0006), run on a <b>superuser</b> administrator connection to the product database
/// before the first migration and again for password rotation. Serialised <b>per database</b> with a transaction-level
/// advisory lock (advisory locks are database-local, while the roles are cluster-global: concurrent provisioning of two
/// databases of one cluster is not serialised and may fail, e.g. with a duplicate-role error; rerun it).
/// First it fails (<c>AL012</c>) if a database-wide or all-roles setting (<c>ALTER DATABASE … SET</c>,
/// <c>ALTER ROLE ALL [IN DATABASE …] SET</c>) could change trigger, search-path, row-security or ALIAS session behaviour
/// (<c>session_replication_role</c>, <c>search_path</c>, <c>row_security</c>, <c>app.*</c>, <c>alias.*</c>; names
/// compared case-insensitively), or if the server-level <c>session_replication_role</c> (configuration file,
/// <c>ALTER SYSTEM</c>) is not <c>origin</c>; and (<c>AL013</c>) if PUBLIC holds any privilege on a configuration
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
/// triggers); on any database more than <c>CONNECT</c> (<c>CONNECT, CREATE</c> for the migrator); in this database, any
/// grant (<c>pg_shdepend</c> ACL dependency) other than on the module schemas and the relations, functions and types inside
/// them, so grants on catalog functions, other schemas, large objects, languages, foreign servers or default privileges of
/// other roles fail; any shared-object grant other than on databases (e.g. tablespaces); and for <c>alias_migrator</c>,
/// default privileges (<c>pg_default_acl</c>) other than exactly the S-05 global <c>REVOKE EXECUTE ON FUNCTIONS FROM
/// PUBLIC</c> row, which must be present once migration <c>RevokeDefaultFunctionExecute</c> is recorded;</item>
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
    // Serialises concurrent provisioning of the same database (concurrent deploys). Database-local only: provisioning of
    // two databases of one cluster is not serialised, although the roles are cluster-global.
    private const string LockSql = "SELECT pg_advisory_xact_lock(hashtext('alias.provision-roles'))";

    // Literal SQL only (no string building): values travel as parameters into transaction-local settings,
    // and the DO block quotes them with format('%L').
    private const string StageVerifiersSql =
        "SELECT set_config('alias.provision.migrator', @migrator, true), " +
        "set_config('alias.provision.app', @app, true), " +
        "set_config('alias.provision.audit_reader', @audit_reader, true)";

    private const string ProvisionSql = """
        DO $provision$
        DECLARE
            role_name text;
            role_oid oid;
            db_oid oid := (SELECT oid FROM pg_database WHERE datname = current_database());
            module_schemas text[] := ARRAY['core', 'connect', 'crm'];
            allowed_schemas text[] := ARRAY['core', 'connect', 'crm', 'pg_toast'];
            s05_applied boolean;
        BEGIN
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

            -- Server-level value (configuration file, ALTER SYSTEM, command line) as seen by a new session.
            IF (SELECT reset_val FROM pg_settings WHERE name = 'session_replication_role') <> 'origin' THEN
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
                             AND a.privilege_type <> ALL (CASE WHEN role_name = 'alias_migrator'
                                                               THEN ARRAY['CONNECT', 'CREATE'] ELSE ARRAY['CONNECT'] END)) THEN
                    RAISE EXCEPTION 'role % holds database privileges beyond CONNECT (migrator: CONNECT, CREATE); revoke them', role_name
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

                -- The only expected default-privilege row of the migrator is migration RevokeDefaultFunctionExecute (S-05):
                -- global, functions, PUBLIC EXECUTE removed, so only the owner's implicit EXECUTE remains.
                IF role_name = 'alias_migrator' AND EXISTS (
                    SELECT 1 FROM pg_default_acl d
                    WHERE d.defaclrole = role_oid
                      AND (d.defaclnamespace <> 0 OR d.defaclobjtype <> 'f'
                           OR d.defaclacl IS DISTINCT FROM ARRAY[makeaclitem(role_oid, role_oid, 'EXECUTE', false)])) THEN
                    RAISE EXCEPTION 'role % has unexpected default privileges (ALTER DEFAULT PRIVILEGES FOR ROLE %); only the global REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC is expected', role_name, role_name
                        USING ERRCODE = 'AL013';
                END IF;

                -- Once that migration is applied, the row must exist (reverting it re-enables PUBLIC EXECUTE on new functions).
                IF role_name = 'alias_migrator' AND to_regclass('core.__ef_migrations_core') IS NOT NULL THEN
                    EXECUTE 'SELECT EXISTS (SELECT 1 FROM core.__ef_migrations_core WHERE migration_id LIKE ''%\_RevokeDefaultFunctionExecute'')'
                        INTO s05_applied;
                    IF s05_applied AND NOT EXISTS (SELECT 1 FROM pg_default_acl d WHERE d.defaclrole = role_oid) THEN
                        RAISE EXCEPTION 'role % lost the default privileges of migration RevokeDefaultFunctionExecute (PUBLIC EXECUTE on new functions is back)', role_name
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

    public static async Task ProvisionAsync(string adminConnectionString, DatabaseRolePasswords passwords, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(passwords);
        var verifiers = (
            Migrator: ScramSha256Verifier.Create(passwords.Migrator),
            App: ScramSha256Verifier.Create(passwords.App),
            AuditReader: ScramSha256Verifier.Create(passwords.AuditReader));

        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var serialise = new NpgsqlCommand(LockSql, connection, transaction))
        {
            await serialise.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var stage = new NpgsqlCommand(StageVerifiersSql, connection, transaction))
        {
            stage.Parameters.AddWithValue("migrator", verifiers.Migrator);
            stage.Parameters.AddWithValue("app", verifiers.App);
            stage.Parameters.AddWithValue("audit_reader", verifiers.AuditReader);
            await stage.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var provision = new NpgsqlCommand(ProvisionSql, connection, transaction))
        {
            await provision.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
