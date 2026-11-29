using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alias.Crm.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialCrm : Migration
{
    private static readonly string[] ColumnsCompanyIdName = ["company_id", "name"];

    private static readonly string[] ColumnsCompanyIdCode = ["company_id", "code"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "crm");

        migrationBuilder.CreateTable(
            name: "accounts",
            schema: "crm",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                ice = table.Column<string>(type: "text", nullable: true),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                country_code = table.Column<string>(type: "char(2)", nullable: false, defaultValue: "MA"),
                source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_accounts", x => x.id);
                table.UniqueConstraint("ak_accounts_company_id_id", x => new { x.company_id, x.id });
                table.CheckConstraint("ck_accounts_code_length", "code IS NULL OR char_length(code) BETWEEN 1 AND 30");
                table.CheckConstraint("ck_accounts_country_code_format", "country_code ~ '^[A-Z]{2}$'");
                table.CheckConstraint("ck_accounts_ice_format", "ice ~ '^[0-9]{15}$'");
                table.CheckConstraint("ck_accounts_name_length", "char_length(name) BETWEEN 2 AND 200");
                table.CheckConstraint("ck_accounts_source", "source IN ('manual', 'erp')");
                table.ForeignKey(
                    name: "fk_accounts_companies_company_id",
                    column: x => x.company_id,
                    principalSchema: "core",
                    principalTable: "companies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_accounts_users_created_by",
                    column: x => x.created_by,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_accounts_users_updated_by",
                    column: x => x.updated_by,
                    principalSchema: "core",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_accounts_company_id_name",
            schema: "crm",
            table: "accounts",
            columns: ColumnsCompanyIdName);

        migrationBuilder.CreateIndex(
            name: "ix_accounts_created_by",
            schema: "crm",
            table: "accounts",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_accounts_updated_by",
            schema: "crm",
            table: "accounts",
            column: "updated_by");

        migrationBuilder.CreateIndex(
            name: "ux_accounts_company_id_code",
            schema: "crm",
            table: "accounts",
            columns: ColumnsCompanyIdCode,
            unique: true,
            filter: "code IS NOT NULL");

        migrationBuilder.Sql(
            """
            -- ADR-0004 §5: company_id is immutable (shared trigger function from the Core module).
            CREATE TRIGGER trg_accounts_company_id_immutable
                BEFORE UPDATE ON crm.accounts
                FOR EACH ROW EXECUTE FUNCTION core.reject_company_id_change();

            -- ADR-0006 privileges: the runtime role gets DML only; the audit reader has nothing here.
            REVOKE ALL ON SCHEMA crm FROM PUBLIC;
            GRANT USAGE ON SCHEMA crm TO alias_app;
            GRANT SELECT, INSERT, UPDATE, DELETE ON crm.accounts TO alias_app;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "accounts",
            schema: "crm");
    }
}
