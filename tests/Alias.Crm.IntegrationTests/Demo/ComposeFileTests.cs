using Alias.Connect.Runtime;
using Alias.Seed;

namespace Alias.Crm.IntegrationTests.Demo;

/// <summary>The demo's compose file repeats ids that the seeder defines.</summary>
public sealed class ComposeFileTests
{
    [Fact(DisplayName = "The compose file sets the credential variable of each seeded mock connection, and no other")]
    public void CredentialVariablesMatchTheSeeder()
    {
        var actual = File.ReadLines(Path.Combine(RepositoryRoot(), "deploy", "compose.demo.yml"))
            .Select(static line => line.Trim())
            .Where(static line => line.StartsWith("ALIAS_ERP_", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        string[] expected =
        [
            Variable(SyntheticSeeder.AtlasConnectionId) + ": ${ALIAS_DEMO_ERP_ATLAS:-}",
            Variable(SyntheticSeeder.OasisConnectionId) + ": ${ALIAS_DEMO_ERP_OASIS:-}"
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual);
    }

    private static string Variable(Guid connectionId) => CredentialBinding.EnvironmentReference(connectionId)["env:".Length..];

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AliasBusinessSuite.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new FileNotFoundException("AliasBusinessSuite.slnx not found above " + AppContext.BaseDirectory);
    }
}
