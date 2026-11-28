using System.Security.Cryptography;
using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Host.Database;
using Alias.Crm.IntegrationTests.Database;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>
/// One disposable PostgreSQL 18 container per test run (Testcontainers; Docker must be running — these tests are
/// never skipped or mocked). Database <c>alias_test</c> is provisioned with the three ADR-0006 roles and migrated by
/// the product's migration bundle as <c>alias_migrator</c>. All passwords are generated at run time.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    /// <summary>PostgreSQL 18.6 (Alpine 3.24), published 2026-11-05, pinned by multi-arch index digest.</summary>
    public const string Image = "postgres:18.6-alpine3.24@sha256:9ba53c7d41ea093baf5c1ba635ba5434c4f979880527d49bb7d9237d3193085b";

    public const string Database = "alias_test";

    private PostgreSqlContainer? _container;

    public DatabaseRolePasswords Passwords { get; } = new(NewPassword(), NewPassword(), NewPassword());

    private PostgreSqlContainer Container => _container ?? throw new InvalidOperationException("Container not started.");

    public static string NewPassword() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_');

    /// <summary>Superuser connection (test administrator only — never used by product code at runtime).</summary>
    public string Admin(string database = Database) =>
        new NpgsqlConnectionStringBuilder(Container.GetConnectionString()) { Database = database, Pooling = false }.ConnectionString;

    public string Migrator(string database = Database) => As(DatabaseRoles.Migrator, Passwords.Migrator, database);

    public string App(string database = Database) => As(DatabaseRoles.App, Passwords.App, database);

    public string AuditReader(string database = Database) => As(DatabaseRoles.AuditReader, Passwords.AuditReader, database);

    public async ValueTask InitializeAsync()
    {
        _container = new PostgreSqlBuilder(Image)
            .WithDatabase(Database)
            .WithUsername("alias_test_admin")
            .WithPassword(NewPassword())
            .Build();
        await _container.StartAsync().ConfigureAwait(false);

        await DatabaseRoleProvisioner.ProvisionAsync(Admin(), Passwords, CancellationToken.None).ConfigureAwait(false);
        await ModuleMigrator.MigrateAsync(Migrator(), CrmDatabase.Modules, CancellationToken.None).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }

    private string As(string role, string password, string database) =>
        new NpgsqlConnectionStringBuilder(Container.GetConnectionString())
        {
            Database = database,
            Username = role,
            Password = password,
            Pooling = false,
        }.ConnectionString;
}
