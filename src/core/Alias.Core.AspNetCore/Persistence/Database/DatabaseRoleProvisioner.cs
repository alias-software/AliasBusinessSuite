using Npgsql;

namespace Alias.Core.AspNetCore.Persistence.Database;

/// <summary>
/// Idempotent deploy-time step (ADR-0006), run on an <b>administrator</b> connection to the product database before the
/// first migration: creates or updates the three roles of <see cref="DatabaseRoles"/>, sets their passwords from SCRAM
/// verifiers computed client-side, and sets database-level privileges (only the migrator may create schemas).
/// It refuses roles that already exist with dangerous attributes (superuser, createrole, createdb, replication,
/// bypassrls) or role memberships, instead of silently trusting them. Schema/table grants live in the migrations.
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
            role_row pg_roles%ROWTYPE;
        BEGIN
            FOREACH role_name IN ARRAY ARRAY['alias_migrator', 'alias_app', 'alias_audit_reader'] LOOP
                SELECT * INTO role_row FROM pg_roles WHERE rolname = role_name;
                IF NOT FOUND THEN
                    EXECUTE format(
                        'CREATE ROLE %I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS NOINHERIT',
                        role_name);
                ELSIF role_row.rolsuper OR role_row.rolcreaterole OR role_row.rolcreatedb
                      OR role_row.rolreplication OR role_row.rolbypassrls THEN
                    RAISE EXCEPTION 'role % exists with elevated attributes; fix it manually before provisioning', role_name
                        USING ERRCODE = 'AL010';
                ELSIF EXISTS (SELECT 1 FROM pg_auth_members WHERE member = role_row.oid) THEN
                    RAISE EXCEPTION 'role % is a member of another role; ALIAS roles must not inherit privileges', role_name
                        USING ERRCODE = 'AL010';
                END IF;
            END LOOP;

            EXECUTE format('ALTER ROLE alias_migrator LOGIN PASSWORD %L', current_setting('alias.provision.migrator'));
            EXECUTE format('ALTER ROLE alias_app LOGIN PASSWORD %L', current_setting('alias.provision.app'));
            EXECUTE format('ALTER ROLE alias_audit_reader LOGIN PASSWORD %L', current_setting('alias.provision.audit_reader'));

            EXECUTE format('REVOKE ALL ON DATABASE %I FROM PUBLIC', current_database());
            EXECUTE format('GRANT CONNECT, CREATE ON DATABASE %I TO alias_migrator', current_database());
            EXECUTE format('GRANT CONNECT ON DATABASE %I TO alias_app, alias_audit_reader', current_database());
            EXECUTE format('REVOKE CREATE ON SCHEMA public FROM PUBLIC');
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
