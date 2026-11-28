using Npgsql;

namespace Alias.Core.AspNetCore.Persistence.Database;

/// <summary>
/// Idempotent deploy-time step (ADR-0006), run on a <b>superuser</b> administrator connection to the product database
/// before the first migration. For each role of <see cref="DatabaseRoles"/> it:
/// <list type="bullet">
/// <item>creates the role if missing; on every run (re)applies <c>LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION
/// NOBYPASSRLS NOINHERIT</c>, so an elevated pre-existing role is reset (needs superuser for SUPERUSER/REPLICATION/BYPASSRLS);</item>
/// <item>fails (SQLSTATE <c>AL010</c>) if the role is a member of another role <b>or</b> another role is a member of it
/// (privilege inheritance in either direction);</item>
/// <item>fails (<c>AL011</c>) on unexpected ownership (checked in this database, plus database ownership cluster-wide):
/// <c>alias_app</c>/<c>alias_audit_reader</c> must own no database,
/// schema, relation or function; <c>alias_migrator</c> may own only the module schemas <c>core</c>, <c>connect</c>,
/// <c>crm</c> and objects inside them;</item>
/// <item>sets the password from a SCRAM-SHA-256 verifier computed client-side.</item>
/// </list>
/// Finally it revokes database privileges from PUBLIC and lets only the migrator create schemas. Schema and table grants
/// live in the migrations.
/// </summary>
public static class DatabaseRoleProvisioner
{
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
            module_schemas text[] := ARRAY['core', 'connect', 'crm'];
        BEGIN
            FOREACH role_name IN ARRAY ARRAY['alias_migrator', 'alias_app', 'alias_audit_reader'] LOOP
                SELECT oid INTO role_oid FROM pg_roles WHERE rolname = role_name;
                IF NOT FOUND THEN
                    EXECUTE format('CREATE ROLE %I', role_name);
                    SELECT oid INTO role_oid FROM pg_roles WHERE rolname = role_name;
                END IF;

                EXECUTE format(
                    'ALTER ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS NOINHERIT',
                    role_name);

                IF EXISTS (SELECT 1 FROM pg_auth_members WHERE member = role_oid OR roleid = role_oid) THEN
                    RAISE EXCEPTION 'role % has role memberships (as member or as granted role); ALIAS roles must not share privileges', role_name
                        USING ERRCODE = 'AL010';
                END IF;

                IF role_name <> 'alias_migrator' THEN
                    IF EXISTS (SELECT 1 FROM pg_database WHERE datdba = role_oid)
                       OR EXISTS (SELECT 1 FROM pg_namespace WHERE nspowner = role_oid)
                       OR EXISTS (SELECT 1 FROM pg_class WHERE relowner = role_oid)
                       OR EXISTS (SELECT 1 FROM pg_proc WHERE proowner = role_oid) THEN
                        RAISE EXCEPTION 'role % owns database objects; it must own nothing', role_name
                            USING ERRCODE = 'AL011';
                    END IF;
                ELSIF EXISTS (SELECT 1 FROM pg_database WHERE datdba = role_oid)
                   OR EXISTS (SELECT 1 FROM pg_namespace WHERE nspowner = role_oid AND nspname <> ALL (module_schemas))
                   OR EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                              WHERE c.relowner = role_oid AND n.nspname <> ALL (module_schemas))
                   OR EXISTS (SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                              WHERE p.proowner = role_oid AND n.nspname <> ALL (module_schemas)) THEN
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
