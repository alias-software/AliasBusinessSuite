using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alias.Connect.Runtime.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialConnect : Migration
{
    private static readonly string[] ColumnsCompanyIdId = ["company_id", "id"];

    private static readonly string[] ColumnsCompanyIdConnectionId = ["company_id", "connection_id"];

    private static readonly string[] ColumnsCompanyIdSyncRunId = ["company_id", "sync_run_id"];

    private static readonly string[] ColumnsCompanyIdAliasObjectId = ["company_id", "alias_object_id"];

    private static readonly string[] ColumnsCompanyIdConnectionIdObjectTypeExternalId = ["company_id", "connection_id", "object_type", "external_id"];

    private static readonly string[] ColumnsCompanyIdStartedAt = ["company_id", "started_at"];

    private static readonly string[] ColumnsConnectionIdObjectType = ["connection_id", "object_type"];

    private static readonly string[] ColumnsCompanyIdConnectionIdObjectType = ["company_id", "connection_id", "object_type"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "connect");

        migrationBuilder.CreateTable(
            name: "connections",
            schema: "connect",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                adapter_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                adapter_profile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                settings = table.Column<string>(type: "jsonb", nullable: true),
                secret_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_connections", x => x.id);
                table.UniqueConstraint("ak_connections_company_id_id", x => new { x.company_id, x.id });
                table.ForeignKey(
                    name: "fk_connections_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "external_links",
            schema: "connect",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                object_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                external_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                alias_object_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_links", x => x.id);
                table.UniqueConstraint("ak_external_links_company_id_id", x => new { x.company_id, x.id });
                table.ForeignKey(
                    name: "fk_external_links_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_external_links_connections_company_id_connection_id",
                    columns: x => new { x.company_id, x.connection_id },
                    principalSchema: "connect",
                    principalTable: "connections",
                    principalColumns: ColumnsCompanyIdId,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "sync_runs",
            schema: "connect",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                object_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                lease_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                triggered_by = table.Column<Guid>(type: "uuid", nullable: true),
                records_read = table.Column<int>(type: "integer", nullable: false),
                records_created = table.Column<int>(type: "integer", nullable: false),
                records_updated = table.Column<int>(type: "integer", nullable: false),
                records_skipped = table.Column<int>(type: "integer", nullable: false),
                records_failed = table.Column<int>(type: "integer", nullable: false),
                error_summary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sync_runs", x => x.id);
                table.UniqueConstraint("ak_sync_runs_company_id_id", x => new { x.company_id, x.id });
                table.CheckConstraint("ck_sync_runs_counters_non_negative", "records_read >= 0 AND records_created >= 0 AND records_updated >= 0 AND records_skipped >= 0 AND records_failed >= 0");
                table.CheckConstraint("ck_sync_runs_finished_iff_not_running", "(status = 'running') = (finished_at IS NULL)");
                table.CheckConstraint("ck_sync_runs_running_has_lease", "status <> 'running' OR lease_expires_at IS NOT NULL");
                table.CheckConstraint("ck_sync_runs_status", "status IN ('running', 'succeeded', 'failed', 'partial', 'interrupted')");
                table.ForeignKey(
                    name: "fk_sync_runs_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_sync_runs_connections_company_id_connection_id",
                    columns: x => new { x.company_id, x.connection_id },
                    principalSchema: "connect",
                    principalTable: "connections",
                    principalColumns: ColumnsCompanyIdId,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "sync_watermarks",
            schema: "connect",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                object_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                change_marker = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sync_watermarks", x => x.id);
                table.UniqueConstraint("ak_sync_watermarks_company_id_id", x => new { x.company_id, x.id });
                table.ForeignKey(
                    name: "fk_sync_watermarks_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_sync_watermarks_connections_company_id_connection_id",
                    columns: x => new { x.company_id, x.connection_id },
                    principalSchema: "connect",
                    principalTable: "connections",
                    principalColumns: ColumnsCompanyIdId,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "dead_letters",
            schema: "connect",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                connection_id = table.Column<Guid>(type: "uuid", nullable: false),
                sync_run_id = table.Column<Guid>(type: "uuid", nullable: false),
                object_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                external_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_dead_letters", x => x.id);
                table.UniqueConstraint("ak_dead_letters_company_id_id", x => new { x.company_id, x.id });
                table.ForeignKey(
                    name: "fk_dead_letters_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_dead_letters_connections_company_id_connection_id",
                    columns: x => new { x.company_id, x.connection_id },
                    principalSchema: "connect",
                    principalTable: "connections",
                    principalColumns: ColumnsCompanyIdId,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_dead_letters_sync_runs_company_id_sync_run_id",
                    columns: x => new { x.company_id, x.sync_run_id },
                    principalSchema: "connect",
                    principalTable: "sync_runs",
                    principalColumns: ColumnsCompanyIdId,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_dead_letters_company_id_connection_id",
            schema: "connect",
            table: "dead_letters",
            columns: ColumnsCompanyIdConnectionId);

        migrationBuilder.CreateIndex(
            name: "ix_dead_letters_company_id_sync_run_id",
            schema: "connect",
            table: "dead_letters",
            columns: ColumnsCompanyIdSyncRunId);

        migrationBuilder.CreateIndex(
            name: "ix_external_links_company_id_alias_object_id",
            schema: "connect",
            table: "external_links",
            columns: ColumnsCompanyIdAliasObjectId);

        migrationBuilder.CreateIndex(
            name: "ux_external_links_company_connection_object_external_id",
            schema: "connect",
            table: "external_links",
            columns: ColumnsCompanyIdConnectionIdObjectTypeExternalId,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_sync_runs_company_id_connection_id",
            schema: "connect",
            table: "sync_runs",
            columns: ColumnsCompanyIdConnectionId);

        migrationBuilder.CreateIndex(
            name: "ix_sync_runs_company_id_started_at",
            schema: "connect",
            table: "sync_runs",
            columns: ColumnsCompanyIdStartedAt);

        migrationBuilder.CreateIndex(
            name: "ux_sync_runs_one_running_per_connection_object",
            schema: "connect",
            table: "sync_runs",
            columns: ColumnsConnectionIdObjectType,
            unique: true,
            filter: "status = 'running'");

        migrationBuilder.CreateIndex(
            name: "ix_sync_watermarks_company_id_connection_id_object_type",
            schema: "connect",
            table: "sync_watermarks",
            columns: ColumnsCompanyIdConnectionIdObjectType,
            unique: true);

        migrationBuilder.Sql(
            """
            -- ADR-0004 §5: company_id is immutable (shared trigger function from the Core module).
            CREATE TRIGGER trg_connections_company_id_immutable
                BEFORE UPDATE ON connect.connections
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();
            CREATE TRIGGER trg_external_links_company_id_immutable
                BEFORE UPDATE ON connect.external_links
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();
            CREATE TRIGGER trg_sync_runs_company_id_immutable
                BEFORE UPDATE ON connect.sync_runs
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();
            CREATE TRIGGER trg_sync_watermarks_company_id_immutable
                BEFORE UPDATE ON connect.sync_watermarks
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();
            CREATE TRIGGER trg_dead_letters_company_id_immutable
                BEFORE UPDATE ON connect.dead_letters
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();

            -- ADR-0006 privileges: the runtime role gets DML only; the audit reader has nothing here.
            REVOKE ALL ON SCHEMA connect FROM PUBLIC;
            GRANT USAGE ON SCHEMA connect TO alias_app;
            GRANT SELECT, INSERT, UPDATE, DELETE ON
                connect.connections, connect.external_links, connect.sync_runs, connect.sync_watermarks, connect.dead_letters
                TO alias_app;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "dead_letters",
            schema: "connect");

        migrationBuilder.DropTable(
            name: "external_links",
            schema: "connect");

        migrationBuilder.DropTable(
            name: "sync_watermarks",
            schema: "connect");

        migrationBuilder.DropTable(
            name: "sync_runs",
            schema: "connect");

        migrationBuilder.DropTable(
            name: "connections",
            schema: "connect");
    }
}
