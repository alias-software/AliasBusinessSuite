using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alias.Core.AspNetCore.Persistence.Migrations;

/// <inheritdoc />
public partial class RevokeDefaultFunctionExecute : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            -- Review S-05: functions created later by the migrator are not executable by PUBLIC unless a migration grants it
            -- explicitly (the trigger functions of InitialCore already revoke PUBLIC EXECUTE individually).
            ALTER DEFAULT PRIVILEGES FOR ROLE alias_migrator REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            ALTER DEFAULT PRIVILEGES FOR ROLE alias_migrator GRANT EXECUTE ON FUNCTIONS TO PUBLIC;
            """);
    }
}
