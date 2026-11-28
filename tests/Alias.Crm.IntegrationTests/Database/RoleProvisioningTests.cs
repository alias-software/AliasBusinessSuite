using Alias.Core.AspNetCore.Persistence.Database;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// AT-M1-18 (provisioning): pre-existing roles are reset or refused. Runs in its <b>own</b> container because it
/// deliberately corrupts the global ALIAS roles, which would disturb the shared fixture.
/// </summary>
public sealed class RoleProvisioningTests : IAsyncLifetime
{
    private PostgreSqlContainer? _container;

    private readonly DatabaseRolePasswords _passwords = new(PostgresFixture.NewPassword(), PostgresFixture.NewPassword(), PostgresFixture.NewPassword());

    private string Admin => new NpgsqlConnectionStringBuilder(_container!.GetConnectionString()) { Pooling = false }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        _container = new PostgreSqlBuilder(PostgresFixture.Image)
            .WithDatabase("alias_test_provisioning")
            .WithUsername("test_admin")
            .WithPassword(PostgresFixture.NewPassword())
            .Build();
        await _container.StartAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }

    [Fact(DisplayName = "AT-M1-18 provisioning resets elevated attributes of pre existing roles")]
    public async Task ProvisioningResetsElevatedAttributesOfPreExistingRoles()
    {
        await Sql.ExecAsync(Admin, "CREATE ROLE alias_app LOGIN SUPERUSER BYPASSRLS CREATEDB CREATEROLE REPLICATION INHERIT");
        await Sql.ExecAsync(Admin, "CREATE ROLE alias_audit_reader LOGIN BYPASSRLS");

        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);

        Assert.Empty(await Sql.ColumnAsync(
            Admin,
            """
            SELECT rolname::text FROM pg_roles
            WHERE rolname IN ('alias_migrator', 'alias_app', 'alias_audit_reader')
              AND (rolsuper OR rolbypassrls OR rolcreatedb OR rolcreaterole OR rolreplication OR rolinherit OR NOT rolcanlogin)
            """));
        Assert.Equal(3L, await Sql.ScalarAsync<long>(Admin, "SELECT count(*) FROM pg_roles WHERE rolname LIKE 'alias\\_%'"));

        // Idempotent: a second run succeeds and changes nothing harmful.
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
    }

    [Theory(DisplayName = "AT-M1-18 provisioning fails when an alias role has memberships in either direction")]
    [InlineData("GRANT alias_app TO alias_test_member")]
    [InlineData("GRANT alias_test_member TO alias_app")]
    public async Task ProvisioningFailsWhenAnAliasRoleHasMembershipsInEitherDirection(string grant)
    {
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
        await Sql.ExecAsync(Admin, "CREATE ROLE alias_test_member NOLOGIN");
        await Sql.ExecAsync(Admin, grant);

        try
        {
            var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
            Assert.Equal("AL010", exception.SqlState);
        }
        finally
        {
            await Sql.ExecAsync(Admin, "DROP ROLE alias_test_member");
        }

        // Membership removed (dropped with the probe role): provisioning succeeds again.
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
    }

    [Fact(DisplayName = "AT-M1-18 provisioning fails when the runtime role owns objects")]
    public async Task ProvisioningFailsWhenTheRuntimeRoleOwnsObjects()
    {
        await DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken);
        await Sql.ExecAsync(Admin, "CREATE TABLE public.alias_test_owned (id int)");
        await Sql.ExecAsync(Admin, "ALTER TABLE public.alias_test_owned OWNER TO alias_app");

        try
        {
            var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                DatabaseRoleProvisioner.ProvisionAsync(Admin, _passwords, TestContext.Current.CancellationToken));
            Assert.Equal("AL011", exception.SqlState);
        }
        finally
        {
            await Sql.ExecAsync(Admin, "DROP TABLE public.alias_test_owned");
        }
    }
}
