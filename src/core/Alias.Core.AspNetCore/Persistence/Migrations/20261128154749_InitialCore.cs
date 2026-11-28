using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Alias.Core.AspNetCore.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialCore : Migration
{
    private static readonly string[] ColumnsCompanyIdId = ["company_id", "id"];

    private static readonly string[] ColumnsCompanyIdObjectId = ["company_id", "object_id"];

    private static readonly string[] ColumnsCompanyIdOccurredAt = ["company_id", "occurred_at"];

    private static readonly string[] ColumnsCompanyIdPrincipalIdOperationKey = ["company_id", "principal_id", "operation", "key"];

    private static readonly string[] ColumnsCompanyIdMembershipId = ["company_id", "membership_id"];

    private static readonly string[] ColumnsMembershipIdRoleId = ["membership_id", "role_id"];

    private static readonly string[] ColumnsCompanyIdUserId = ["company_id", "user_id"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "core");

        migrationBuilder.CreateTable(
            name: "audit_events",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                actor_display = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: true),
                action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                object_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                object_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                correlation_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                client_ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                changes = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_events", x => x.id);
                table.CheckConstraint("ck_audit_events_outcome", "outcome IN ('success', 'denied', 'failed')");
            });

        migrationBuilder.CreateTable(
            name: "companies",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_companies", x => x.id);
                table.CheckConstraint("ck_companies_name_length", "char_length(name) BETWEEN 1 AND 200");
            });

        migrationBuilder.CreateTable(
            name: "data_protection_keys",
            schema: "core",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                friendly_name = table.Column<string>(type: "text", nullable: true),
                xml = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_data_protection_keys", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "roles",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_roles", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "users",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                is_disabled = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                normalized_user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                normalized_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                email_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                password_hash = table.Column<string>(type: "text", nullable: true),
                security_stamp = table.Column<string>(type: "text", nullable: true),
                concurrency_stamp = table.Column<string>(type: "text", nullable: true),
                phone_number = table.Column<string>(type: "text", nullable: true),
                phone_number_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                two_factor_enabled = table.Column<bool>(type: "boolean", nullable: false),
                lockout_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                lockout_enabled = table.Column<bool>(type: "boolean", nullable: false),
                access_failed_count = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "role_permissions",
            schema: "core",
            columns: table => new
            {
                role_id = table.Column<Guid>(type: "uuid", nullable: false),
                permission = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_role_permissions", x => new { x.role_id, x.permission });
                table.CheckConstraint("ck_role_permissions_permission_format", "permission ~ '^[a-z][a-z0-9_]*(\\.[a-z][a-z0-9_]*)+$'");
                table.ForeignKey(
                    name: "fk_role_permissions_roles_role_id",
                    column: x => x.role_id,
                    principalSchema: "core",
                    principalTable: "roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "idempotency_records",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                operation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                request_fingerprint = table.Column<byte[]>(type: "bytea", nullable: false),
                response_status_code = table.Column<int>(type: "integer", nullable: true),
                response_headers = table.Column<string>(type: "jsonb", nullable: true),
                response_body = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_idempotency_records", x => x.id);
                table.UniqueConstraint("ak_idempotency_records_company_id_id", x => new { x.company_id, x.id });
                table.CheckConstraint("ck_idempotency_records_fingerprint_sha256", "octet_length(request_fingerprint) = 32");
                table.CheckConstraint("ck_idempotency_records_status_code", "response_status_code IS NULL OR response_status_code BETWEEN 100 AND 599");
                table.ForeignKey(
                    name: "fk_idempotency_records_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_idempotency_records_users_principal_id",
                    column: x => x.principal_id,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "memberships",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_memberships", x => x.id);
                table.UniqueConstraint("ak_memberships_company_id_id", x => new { x.company_id, x.id });
                table.ForeignKey(
                    name: "fk_memberships_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_memberships_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "user_claims",
            schema: "core",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_type = table.Column<string>(type: "text", nullable: true),
                claim_value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_claims", x => x.id);
                table.ForeignKey(
                    name: "fk_user_claims_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_logins",
            schema: "core",
            columns: table => new
            {
                login_provider = table.Column<string>(type: "text", nullable: false),
                provider_key = table.Column<string>(type: "text", nullable: false),
                provider_display_name = table.Column<string>(type: "text", nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_logins", x => new { x.login_provider, x.provider_key });
                table.ForeignKey(
                    name: "fk_user_logins_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_tokens",
            schema: "core",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                login_provider = table.Column<string>(type: "text", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_tokens", x => new { x.user_id, x.login_provider, x.name });
                table.ForeignKey(
                    name: "fk_user_tokens_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "membership_roles",
            schema: "core",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                role_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_membership_roles", x => x.id);
                table.UniqueConstraint("ak_membership_roles_company_id_id", x => new { x.company_id, x.id });
                table.ForeignKey(
                    name: "fk_membership_roles_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_membership_roles_memberships_company_id_membership_id",
                    columns: x => new { x.company_id, x.membership_id },
                    principalSchema: "core",
                    principalTable: "memberships",
                    principalColumns: ColumnsCompanyIdId,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_membership_roles_roles_role_id",
                    column: x => x.role_id,
                    principalSchema: "core",
                    principalTable: "roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_company_id_object_id",
            schema: "core",
            table: "audit_events",
            columns: ColumnsCompanyIdObjectId);

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_company_id_occurred_at",
            schema: "core",
            table: "audit_events",
            columns: ColumnsCompanyIdOccurredAt);

        migrationBuilder.CreateIndex(
            name: "ix_idempotency_records_company_id_principal_id_operation_key",
            schema: "core",
            table: "idempotency_records",
            columns: ColumnsCompanyIdPrincipalIdOperationKey,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_idempotency_records_expires_at",
            schema: "core",
            table: "idempotency_records",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_idempotency_records_principal_id",
            schema: "core",
            table: "idempotency_records",
            column: "principal_id");

        migrationBuilder.CreateIndex(
            name: "ix_membership_roles_company_id_membership_id",
            schema: "core",
            table: "membership_roles",
            columns: ColumnsCompanyIdMembershipId);

        migrationBuilder.CreateIndex(
            name: "ix_membership_roles_membership_id_role_id",
            schema: "core",
            table: "membership_roles",
            columns: ColumnsMembershipIdRoleId,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_membership_roles_role_id",
            schema: "core",
            table: "membership_roles",
            column: "role_id");

        migrationBuilder.CreateIndex(
            name: "ix_memberships_company_id_user_id",
            schema: "core",
            table: "memberships",
            columns: ColumnsCompanyIdUserId,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_memberships_user_id",
            schema: "core",
            table: "memberships",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_roles_name",
            schema: "core",
            table: "roles",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_claims_user_id",
            schema: "core",
            table: "user_claims",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_user_logins_user_id",
            schema: "core",
            table: "user_logins",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            schema: "core",
            table: "users",
            column: "normalized_email");

        migrationBuilder.CreateIndex(
            name: "UserNameIndex",
            schema: "core",
            table: "users",
            column: "normalized_user_name",
            unique: true);

        migrationBuilder.Sql(
            """
            -- ADR-0004 §5: company_id is immutable after insert (shared by the Core, Connect and CRM schemas).
            CREATE FUNCTION core.reject_company_id_change() RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog
            AS $fn$
            BEGIN
                IF NEW.company_id IS DISTINCT FROM OLD.company_id THEN
                    RAISE EXCEPTION 'company_id of %.% is immutable', TG_TABLE_SCHEMA, TG_TABLE_NAME
                        USING ERRCODE = 'AL001',
                              HINT = 'Moving data between companies is an explicit, audited operation (ADR-0004).';
                END IF;
                RETURN NEW;
            END
            $fn$;
            REVOKE ALL ON FUNCTION core.reject_company_id_change() FROM PUBLIC;

            -- ADR-0006: audit events are append-only, even for the table owner.
            CREATE FUNCTION core.reject_audit_modification() RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog
            AS $fn$
            BEGIN
                RAISE EXCEPTION 'core.audit_events is append-only (% rejected)', TG_OP
                    USING ERRCODE = 'AL002';
            END
            $fn$;
            REVOKE ALL ON FUNCTION core.reject_audit_modification() FROM PUBLIC;

            CREATE TRIGGER trg_audit_events_append_only
                BEFORE UPDATE OR DELETE ON core.audit_events
                FOR EACH ROW EXECUTE FUNCTION core.reject_audit_modification();
            CREATE TRIGGER trg_audit_events_no_truncate
                BEFORE TRUNCATE ON core.audit_events
                FOR EACH STATEMENT EXECUTE FUNCTION core.reject_audit_modification();

            CREATE TRIGGER trg_memberships_company_id_immutable
                BEFORE UPDATE ON core.memberships
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();
            CREATE TRIGGER trg_membership_roles_company_id_immutable
                BEFORE UPDATE ON core.membership_roles
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();
            CREATE TRIGGER trg_idempotency_records_company_id_immutable
                BEFORE UPDATE ON core.idempotency_records
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();

            -- ADR-0006: the runtime role reads audit events only through this company-filtered view. The audit service sets
            -- app.company_id (SET LOCAL) to the active company; app.audit_tenant_events = 'on' (TenantAdmin only) adds
            -- tenant-level events. Without the setting the view returns nothing.
            CREATE VIEW core.company_audit_events WITH (security_barrier = true) AS
            SELECT id, occurred_at, actor_id, actor_display, company_id, action, object_type, object_id, outcome,
                   correlation_id, client_ip, changes
            FROM core.audit_events
            WHERE company_id = NULLIF(current_setting('app.company_id', true), '')::uuid
               OR (company_id IS NULL AND current_setting('app.audit_tenant_events', true) = 'on');

            -- ADR-0006 privileges. Roles are created beforehand by the role provisioning step (admin connection).
            REVOKE ALL ON SCHEMA core FROM PUBLIC;
            GRANT USAGE ON SCHEMA core TO alias_app, alias_audit_reader;
            GRANT SELECT, INSERT, UPDATE, DELETE ON
                core.companies, core.users, core.user_claims, core.user_logins, core.user_tokens,
                core.memberships, core.roles, core.role_permissions, core.membership_roles, core.idempotency_records
                TO alias_app;
            GRANT SELECT, INSERT ON core.data_protection_keys TO alias_app;
            GRANT USAGE ON SEQUENCE core.user_claims_id_seq, core.data_protection_keys_id_seq TO alias_app;
            GRANT INSERT ON core.audit_events TO alias_app;
            GRANT SELECT ON core.company_audit_events TO alias_app;
            GRANT SELECT ON core.audit_events TO alias_audit_reader;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP VIEW core.company_audit_events;
            """);

        migrationBuilder.DropTable(
            name: "audit_events",
            schema: "core");

        migrationBuilder.DropTable(
            name: "data_protection_keys",
            schema: "core");

        migrationBuilder.DropTable(
            name: "idempotency_records",
            schema: "core");

        migrationBuilder.DropTable(
            name: "membership_roles",
            schema: "core");

        migrationBuilder.DropTable(
            name: "role_permissions",
            schema: "core");

        migrationBuilder.DropTable(
            name: "user_claims",
            schema: "core");

        migrationBuilder.DropTable(
            name: "user_logins",
            schema: "core");

        migrationBuilder.DropTable(
            name: "user_tokens",
            schema: "core");

        migrationBuilder.DropTable(
            name: "memberships",
            schema: "core");

        migrationBuilder.DropTable(
            name: "roles",
            schema: "core");

        migrationBuilder.DropTable(
            name: "companies",
            schema: "core");

        migrationBuilder.DropTable(
            name: "users",
            schema: "core");

        migrationBuilder.Sql(
            """
            DROP FUNCTION core.reject_audit_modification();
            DROP FUNCTION core.reject_company_id_change();
            """);
    }
}
