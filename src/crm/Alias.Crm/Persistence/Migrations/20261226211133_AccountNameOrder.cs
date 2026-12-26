using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alias.Crm.Persistence.Migrations;

/// <summary>
/// The index of the account list follows the list's alphabetical order, which no longer depends on the database locale, and
/// ends with the id. No account, column or right changes.
/// </summary>
public partial class AccountNameOrder : Migration
{
    private static readonly string[] ColumnsCompanyIdNameId = ["company_id", "name", "id"];

    private static readonly string[] CollationsCompanyIdNameId = [null, "und-x-icu", null];

    private static readonly string[] ColumnsCompanyIdName = ["company_id", "name"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_accounts_company_id_name",
            schema: "crm",
            table: "accounts");

        migrationBuilder.CreateIndex(
            name: "ix_accounts_company_id_name_id",
            schema: "crm",
            table: "accounts",
            columns: ColumnsCompanyIdNameId)
            .Annotation("Relational:Collation", CollationsCompanyIdNameId);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_accounts_company_id_name_id",
            schema: "crm",
            table: "accounts");

        migrationBuilder.CreateIndex(
            name: "ix_accounts_company_id_name",
            schema: "crm",
            table: "accounts",
            columns: ColumnsCompanyIdName);
    }
}
