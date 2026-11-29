namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// Tests that (re)provision the cluster-global ALIAS roles on the shared container, or that take locks on shared tables
/// (the convention probe). They run one at a time, after the parallel tests (review F-2). This collection is what
/// serialises them: the provisioner's advisory lock is database-local, and these tests provision <i>different</i>
/// databases of the same cluster, so the lock alone would not serialise their changes to the shared roles (review N-1).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedProvisioning
{
    public const string Name = "Shared-container role provisioning";
}
