using Npgsql;

namespace Alias.Core.AspNetCore.Persistence.Database;

/// <summary>
/// Idempotent deploy-time step (ADR-0006), run on a <b>superuser</b> administrator connection to the product database
/// before the first migration and again for password rotation. Serialised per database with a transaction-level advisory
/// lock. For each role of <see cref="DatabaseRoles"/> it:
/// <list type="bullet">
/// <item>creates the role if missing; on every run (re)applies the attributes <c>LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE
/// NOREPLICATION NOBYPASSRLS NOINHERIT</c> (an elevated pre-existing role is reset; needs superuser);</item>
/// <item>removes per-role configuration (<c>ALTER ROLE … RESET ALL</c>, globally and <c>IN DATABASE</c> this database) and
/// fails (<c>AL012</c>) if any role setting remains for this database or globally, or if a database-wide setting could
/// change trigger, search-path, row-security or ALIAS session behaviour (<c>session_replication_role</c>,
/// <c>search_path</c>, <c>row_security</c>, <c>app.*</c>, <c>alias.*</c>);</item>
/// <item>fails (<c>AL010</c>) if the role is a member of another role <b>or</b> another role is a member of it;</item>
/// <item>fails (<c>AL011</c>) on unexpected ownership: <c>alias_app</c>/<c>alias_audit_reader</c> must own nothing in the
/// cluster (any ownership dependency in <c>pg_shdepend</c>); <c>alias_migrator</c> may own, in this database, only the
/// module schemas <c>core</c>, <c>connect</c>, <c>crm</c> and the relations, functions and types inside them (plus their
/// TOAST tables in <c>pg_toast</c>), and nothing shared (databases, tablespaces) or of any other kind;</item>
/// <item>sets the password from a SCRAM-SHA-256 verifier computed client-side.</item>
/// </list>
/// Finally it revokes database privileges from PUBLIC and lets only the migrator create schemas. Schema and table grants
/// live in the migrations. Not covered: settings or ownership of these cluster-global roles <i>in other databases</i>.
/// </summary>
public static class DatabaseRoleProvisioner
{
    // Serialises concurrent provisioning of the same database (concurrent deploys, parallel tests).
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
        BEGIN
            IF EXISTS (
                SELECT 1 FROM pg_db_role_setting s, unnest(s.setconfig) AS c(setting)
                WHERE s.setrole = 0 AND s.setdatabase = db_oid
                  AND (c.setting LIKE 'session\_replication\_role=%' OR c.setting LIKE 'search\_path=%'
                       OR c.setting LIKE 'row\_security=%' OR c.setting LIKE 'app.%' OR c.setting LIKE 'alias.%')) THEN
                RAISE EXCEPTION 'database % has settings that change trigger, search_path, row security or ALIAS session behaviour; remove them (ALTER DATABASE ... RESET)', current_database()
                    USING ERRCODE = 'AL012';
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
