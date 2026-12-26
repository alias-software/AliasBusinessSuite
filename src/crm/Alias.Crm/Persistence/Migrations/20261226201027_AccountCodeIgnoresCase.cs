using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alias.Crm.Persistence.Migrations;

/// <summary>
/// D-40: account codes are unique per company whatever their case. Existing codes are put in NFC, as new ones are; codes that
/// become the same code, or no longer fit, stop the migration. Down does not restore the decomposed form of a code.
/// </summary>
public partial class AccountCodeIgnoresCase : Migration
{
    private static readonly string[] ColumnsCompanyIdCodeKey = ["company_id", "code_key"];

    private static readonly string[] ColumnsCompanyIdCode = ["company_id", "code"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The errors go to an operator's console and logs: ids only, no code, name or other customer data.
        migrationBuilder.Sql(
            """
            LOCK TABLE crm.accounts IN ACCESS EXCLUSIVE MODE;

            DO $$
            DECLARE
                total bigint;
                listed text;
            BEGIN
                WITH same_code AS (
                    SELECT company_id, array_agg(id ORDER BY id) AS ids
                    FROM crm.accounts
                    WHERE code IS NOT NULL
                    GROUP BY company_id, normalize(casefold(normalize(code) COLLATE "pg_unicode_fast"))
                    HAVING count(*) > 1
                ), numbered AS (
                    SELECT *, row_number() OVER (ORDER BY company_id, ids) AS n FROM same_code
                )
                SELECT count(*), string_agg(
                        format('company %s: accounts %s%s', company_id, array_to_string(ids[1:20], ', '),
                            CASE WHEN cardinality(ids) > 20 THEN format(' and %s more', cardinality(ids) - 20) ELSE '' END),
                        '; ' ORDER BY n) FILTER (WHERE n <= 20)
                INTO total, listed
                FROM numbered;
                IF total > 0 THEN
                    RAISE EXCEPTION USING MESSAGE = format(
                        'Nothing was migrated. Account codes now ignore upper and lower case, and %s group(s) of accounts of one '
                        'company have the same code. First groups: %s. In each group, change or empty the code '
                        '(crm.accounts.code) of every account but one, then migrate again.',
                        total, listed);
                END IF;

                WITH too_long AS (
                    SELECT company_id, id, row_number() OVER (ORDER BY company_id, id) AS n
                    FROM crm.accounts
                    WHERE char_length(normalize(code)) > 30
                )
                SELECT count(*), string_agg(format('company %s: account %s', company_id, id), '; ' ORDER BY n) FILTER (WHERE n <= 20)
                INTO total, listed
                FROM too_long;
                IF total > 0 THEN
                    RAISE EXCEPTION USING MESSAGE = format(
                        'Nothing was migrated. Account codes are now stored in Unicode NFC, and the code of %s account(s) is longer '
                        'than 30 characters in that form. First accounts: %s. Shorten or empty these codes (crm.accounts.code), '
                        'then migrate again.',
                        total, listed);
                END IF;
            END
            $$;

            -- The same visible text: not an edit of the account, so updated_at and updated_by stay and nothing is audited.
            UPDATE crm.accounts SET code = normalize(code) WHERE code IS NOT NFC NORMALIZED;
            """);

        migrationBuilder.DropIndex(
            name: "ux_accounts_company_id_code",
            schema: "crm",
            table: "accounts");

        migrationBuilder.AddColumn<string>(
            name: "code_key",
            schema: "crm",
            table: "accounts",
            type: "text",
            nullable: true,
            computedColumnSql: "normalize(casefold(normalize(code) COLLATE \"pg_unicode_fast\"))",
            stored: true,
            collation: "C");

        migrationBuilder.CreateIndex(
            name: "ux_accounts_company_id_code",
            schema: "crm",
            table: "accounts",
            columns: ColumnsCompanyIdCodeKey,
            unique: true,
            filter: "code IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ux_accounts_company_id_code",
            schema: "crm",
            table: "accounts");

        migrationBuilder.DropColumn(
            name: "code_key",
            schema: "crm",
            table: "accounts");

        migrationBuilder.CreateIndex(
            name: "ux_accounts_company_id_code",
            schema: "crm",
            table: "accounts",
            columns: ColumnsCompanyIdCode,
            unique: true,
            filter: "code IS NOT NULL");
    }
}
