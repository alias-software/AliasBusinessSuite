namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// Tests that (re)provision the cluster-global ALIAS roles on the shared container. They run one at a time, after the
/// parallel tests (review F-2); the provisioner additionally serialises itself with an advisory lock.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedProvisioning
{
    public const string Name = "Shared-container role provisioning";
}
