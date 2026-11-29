using System.Text.RegularExpressions;
using Alias.Core.AspNetCore.Persistence.Database;

namespace Alias.Core.Tests;

/// <summary>
/// Review round 4 (SEC R4-02): the provisioner's DO block runs on a superuser connection and must read only pg_catalog.
/// Checked on the SQL text: no identifier qualified with a module schema or <c>public</c> (outside string literals, which
/// hold the schema names compared with <c>nspname</c>), and every dynamic <c>EXECUTE</c> is DDL built from a literal, never a
/// query that could read a user relation.
/// </summary>
public sealed partial class ProvisionerSqlInvariantsTests
{
    private static readonly string[] DdlVerbs = ["CREATE", "ALTER", "GRANT", "REVOKE"];

    [Fact]
    public void ProvisionSqlHasNoQualifiedUserSchemaIdentifiers()
    {
        Assert.Empty(QualifiedUserSchemaIdentifiers(DatabaseRoleProvisioner.ProvisionSql));
        Assert.DoesNotContain("__ef_migrations", DatabaseRoleProvisioner.ProvisionSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProvisionSqlExecutesOnlyLiteralDdl()
    {
        Assert.Empty(NonDdlExecutes(DatabaseRoleProvisioner.ProvisionSql));
        Assert.Contains(Executes().Matches(WithoutComments(DatabaseRoleProvisioner.ProvisionSql)), m => m.Groups["verb"].Success);
    }

    // The detectors are not vacuous.
    [Theory]
    [InlineData("SELECT 1 FROM core.__ef_migrations_core", 1, 0)]
    [InlineData("SELECT x FROM Public . t", 1, 0)]
    [InlineData("EXECUTE 'SELECT 1 FROM crm.accounts' INTO x", 0, 1)]
    [InlineData("EXECUTE query_text", 0, 1)]
    [InlineData("WHERE nspname = ANY (ARRAY['core', 'connect.x']) -- core.ignored", 0, 0)]
    [InlineData("EXECUTE format('ALTER ROLE %I RESET ALL', r)", 0, 0)]
    public void DetectorsFlagViolationsAndIgnoreLiteralsAndComments(string sql, int qualified, int nonDdl)
    {
        Assert.Equal(qualified, QualifiedUserSchemaIdentifiers(sql).Count);
        Assert.Equal(nonDdl, NonDdlExecutes(sql).Count);
    }

    private static List<string> QualifiedUserSchemaIdentifiers(string sql) =>
        Qualified().Matches(Literals().Replace(WithoutComments(sql), "''")).Select(m => m.Value).ToList();

    private static List<string> NonDdlExecutes(string sql) =>
        Executes().Matches(WithoutComments(sql))
            .Where(m => m.Value.StartsWith("EXECUTE", StringComparison.OrdinalIgnoreCase))
            .Where(m => !m.Groups["verb"].Success || !DdlVerbs.Contains(m.Groups["verb"].Value, StringComparer.OrdinalIgnoreCase))
            .Select(m => m.Value)
            .ToList();

    private static string WithoutComments(string sql) => Comments().Replace(sql, string.Empty);

    [GeneratedRegex("--[^\n]*")]
    private static partial Regex Comments();

    [GeneratedRegex("'(?:[^']|'')*'")]
    private static partial Regex Literals();

    [GeneratedRegex(@"\b(?:core|connect|crm|public)\s*\.\s*[A-Za-z_""]", RegexOptions.IgnoreCase)]
    private static partial Regex Qualified();

    // A string literal is consumed whole (so its contents are never mistaken for code); EXECUTE consumes the literal it
    // is built from and captures its first word.
    [GeneratedRegex(@"'(?:[^']|'')*'|\bEXECUTE\b\s*(?:format\s*\(\s*)?(?:'(?<verb>[A-Za-z]+)(?:[^']|'')*')?", RegexOptions.IgnoreCase)]
    private static partial Regex Executes();
}
