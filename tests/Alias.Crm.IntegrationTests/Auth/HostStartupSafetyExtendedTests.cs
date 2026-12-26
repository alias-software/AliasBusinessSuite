using System.Text;
using Alias.Crm.IntegrationTests.Database;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-18 (host-startup part, review round 1 M-01 / S-01 / S-10): further conditions on the <c>alias_app</c> connection
/// that make the host refuse to start — membership in another role, CREATEROLE, CREATEDB, REPLICATION, BYPASSRLS on its
/// own, a column-level UPDATE grant or TRIGGER on <c>core.audit_events</c>, CREATE on a schema, CREATE or TEMPORARY on the
/// database (review round 3, T03-2), and <c>app.*</c> / <c>alias.*</c> values set at role level or by the connection's
/// startup options. Each condition is produced for real on the dedicated startup database and
/// reverted. Same non-parallel collection as <see cref="HostStartupSafetyTests"/> (cluster-global role changes).
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class HostStartupSafetyExtendedTests
{
    private const string Db = DedicatedDatabase.Startup;

    private readonly PostgresFixture _db;

    public HostStartupSafetyExtendedTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-18 host refuses to start when alias_app has a dangerous role attribute")]
    [InlineData("CREATEROLE", "NOCREATEROLE")]
    [InlineData("CREATEDB", "NOCREATEDB")]
    [InlineData("REPLICATION", "NOREPLICATION")]
    [InlineData("BYPASSRLS", "NOBYPASSRLS")]
    public async Task HostRefusesDangerousRoleAttribute(string attribute, string reset)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Admin(Db), AlterAppRole(attribute));
        try
        {
            await AssertRefusesToStartAsync(_db.App(Db), attribute);
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), AlterAppRole(reset));
        }
    }

    [Fact(DisplayName = "AT-M1-18 host refuses to start when alias_app is a member of another role")]
    public async Task HostRefusesRoleMembership()
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Admin(Db), "CREATE ROLE t03_probe_membership NOLOGIN");
        try
        {
            await Sql.ExecAsync(_db.Admin(Db), "GRANT t03_probe_membership TO alias_app");
            await AssertRefusesToStartAsync(_db.App(Db), "t03_probe_membership");
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), "DROP ROLE t03_probe_membership");
        }
    }

    [Fact(DisplayName = "AT-M1-18 host refuses to start when alias_app may update a column of core.audit_events")]
    public async Task HostRefusesColumnLevelAuditUpdate()
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Migrator(Db), "GRANT UPDATE (outcome) ON core.audit_events TO alias_app");
        try
        {
            await AssertRefusesToStartAsync(_db.App(Db), "core.audit_events");
        }
        finally
        {
            await Sql.ExecAsync(_db.Migrator(Db), "REVOKE UPDATE (outcome) ON core.audit_events FROM alias_app");
        }
    }

    [Fact(DisplayName = "AT-M1-18 host refuses to start when alias_app has TRIGGER on core.audit_events")]
    public async Task HostRefusesAuditTriggerPrivilege()
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Migrator(Db), "GRANT TRIGGER ON core.audit_events TO alias_app");
        try
        {
            var messages = await AssertRefusesToStartAsync(_db.App(Db), "TRIGGER");
            Assert.Contains("core.audit_events", messages, StringComparison.Ordinal);
        }
        finally
        {
            await Sql.ExecAsync(_db.Migrator(Db), "REVOKE TRIGGER ON core.audit_events FROM alias_app");
        }
    }

    [Theory(DisplayName = "AT-M1-18 host refuses to start when alias_app may create objects in a schema")]
    [InlineData("core")]
    [InlineData("public")]
    public async Task HostRefusesSchemaCreatePrivilege(string schema)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);

        // core is owned by the migrator; public by pg_database_owner (granted by the administrator).
        var grantor = schema == "core" ? _db.Migrator(Db) : _db.Admin(Db);
        await Sql.ExecAsync(grantor, SchemaCreateGrant(schema, grant: true));
        try
        {
            var messages = await AssertRefusesToStartAsync(_db.App(Db), "CREATE on schema");
            Assert.Contains(schema, messages, StringComparison.Ordinal);
        }
        finally
        {
            await Sql.ExecAsync(grantor, SchemaCreateGrant(schema, grant: false));
        }
    }

    // T03 follow-up N-1 (implemented in T04, QA probe made permanent): only schemas whose name starts with "pg_" are
    // system schemas; a schema named pgx…, pg1… or PG_… is an ordinary schema and CREATE on it must be refused.
    [Theory(DisplayName = "AT-M1-18 N-1 host refuses CREATE on a schema whose name starts with pg but not with pg_")]
    [InlineData("pgxqa")]
    [InlineData("pg1qa")]
    [InlineData("PG_qa")]
    public async Task HostRefusesCreateOnPgLikeSchema(string schema)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Admin(Db), PgLikeSchema(schema, "create"));
        try
        {
            await Sql.ExecAsync(_db.Admin(Db), PgLikeSchema(schema, "grant"));
            var messages = await AssertRefusesToStartAsync(_db.App(Db), "CREATE on schema");
            Assert.Contains(schema, messages, StringComparison.Ordinal);
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), PgLikeSchema(schema, "drop"));
        }
    }

    [Theory(DisplayName = "AT-M1-18 host refuses to start when alias_app has CREATE or TEMPORARY on the database")]
    [InlineData("CREATE")]
    [InlineData("TEMPORARY")]
    public async Task HostRefusesDatabasePrivilege(string privilege)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Admin(Db), DatabaseGrant(privilege, grant: true));
        try
        {
            var messages = await AssertRefusesToStartAsync(_db.App(Db), privilege);
            Assert.Contains("database", messages, StringComparison.Ordinal);
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), DatabaseGrant(privilege, grant: false));
        }
    }

    // T03 review round 3 follow-up R3-1 (implemented in T04): SET or ALTER SYSTEM on session_replication_role would let
    // the runtime role switch the audit and company-id triggers off (replica mode). Parameter privileges are cluster-wide
    // (pg_parameter_acl), hence this non-parallel collection; revoked in finally.
    [Theory(DisplayName = "AT-M1-18 R3-1 host refuses to start when alias_app may SET or ALTER SYSTEM the parameter session_replication_role")]
    [InlineData("SET")]
    [InlineData("ALTER SYSTEM")]
    public async Task HostRefusesSessionReplicationRoleParameterPrivilege(string privilege)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Admin(Db), ParameterGrant(privilege, grant: true));
        try
        {
            Assert.True(
                await Sql.ScalarAsync<bool>(
                    _db.Admin(Db),
                    "SELECT has_parameter_privilege('alias_app', 'session_replication_role', @privilege)",
                    ("privilege", privilege)),
                "the grant did not take effect");
            var messages = await AssertRefusesToStartAsync(_db.App(Db), "session_replication_role");
            Assert.Contains(privilege, messages, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), ParameterGrant(privilege, grant: false));
        }
    }

    [Fact(DisplayName = "AT-M1-18 host refuses to start when an app setting is preset at role level")]
    public async Task HostRefusesRoleLevelCustomSetting()
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Admin(Db), "ALTER ROLE alias_app SET app.t03_role_probe = 'x'");
        try
        {
            await AssertRefusesToStartAsync(_db.App(Db), "app.t03_role_probe");
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), "ALTER ROLE alias_app RESET ALL");
        }
    }

    [Theory(DisplayName = "AT-M1-18 host refuses to start when the connection string startup options set an app or alias value")]
    [InlineData("-c app.t03_options_probe=1", "app.t03_options_probe")]
    [InlineData("-c alias.t03_options_probe=x", "alias.t03_options_probe")]
    public async Task HostRefusesStartupOptionCustomSetting(string options, string token)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        var connectionString = new NpgsqlConnectionStringBuilder(_db.App(Db)) { Options = options }.ConnectionString;

        await AssertRefusesToStartAsync(connectionString, token);
    }

    [Fact(DisplayName = "AT-M1-18 a malformed connection string is refused with a fixed message")]
    public async Task HostRefusesMalformedConnectionStringWithFixedMessage()
    {
        var messages = await AssertRefusesToStartAsync("Host=localhost;Unknown Keyword With Secret=s3cr3t-value", "malformed");

        Assert.DoesNotContain("s3cr3t-value", messages, StringComparison.Ordinal);
        Assert.DoesNotContain("Unknown Keyword", messages, StringComparison.OrdinalIgnoreCase);
    }

    // Literal statements only (role attributes cannot be parameters).
    private static string AlterAppRole(string attribute) => attribute switch
    {
        "CREATEROLE" => "ALTER ROLE alias_app CREATEROLE",
        "NOCREATEROLE" => "ALTER ROLE alias_app NOCREATEROLE",
        "CREATEDB" => "ALTER ROLE alias_app CREATEDB",
        "NOCREATEDB" => "ALTER ROLE alias_app NOCREATEDB",
        "REPLICATION" => "ALTER ROLE alias_app REPLICATION",
        "NOREPLICATION" => "ALTER ROLE alias_app NOREPLICATION",
        "BYPASSRLS" => "ALTER ROLE alias_app BYPASSRLS",
        "NOBYPASSRLS" => "ALTER ROLE alias_app NOBYPASSRLS",
        _ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, "Unknown role attribute."),
    };

    private static string SchemaCreateGrant(string schema, bool grant) => (schema, grant) switch
    {
        ("core", true) => "GRANT CREATE ON SCHEMA core TO alias_app",
        ("core", false) => "REVOKE CREATE ON SCHEMA core FROM alias_app",
        ("public", true) => "GRANT CREATE ON SCHEMA public TO alias_app",
        ("public", false) => "REVOKE CREATE ON SCHEMA public FROM alias_app",
        _ => throw new ArgumentOutOfRangeException(nameof(schema), schema, "Unknown schema."),
    };

    private static string PgLikeSchema(string schema, string step) => (schema, step) switch
    {
        ("pgxqa", "create") => "CREATE SCHEMA pgxqa",
        ("pgxqa", "grant") => "GRANT CREATE ON SCHEMA pgxqa TO alias_app",
        ("pgxqa", "drop") => "DROP SCHEMA pgxqa CASCADE",
        ("pg1qa", "create") => "CREATE SCHEMA pg1qa",
        ("pg1qa", "grant") => "GRANT CREATE ON SCHEMA pg1qa TO alias_app",
        ("pg1qa", "drop") => "DROP SCHEMA pg1qa CASCADE",
        ("PG_qa", "create") => "CREATE SCHEMA \"PG_qa\"",
        ("PG_qa", "grant") => "GRANT CREATE ON SCHEMA \"PG_qa\" TO alias_app",
        ("PG_qa", "drop") => "DROP SCHEMA \"PG_qa\" CASCADE",
        _ => throw new ArgumentOutOfRangeException(nameof(schema), schema, "Unknown probe schema."),
    };

    private static string DatabaseGrant(string privilege, bool grant) => (privilege, grant) switch
    {
        ("CREATE", true) => $"GRANT CREATE ON DATABASE {Db} TO alias_app",
        ("CREATE", false) => $"REVOKE CREATE ON DATABASE {Db} FROM alias_app",
        ("TEMPORARY", true) => $"GRANT TEMPORARY ON DATABASE {Db} TO alias_app",
        ("TEMPORARY", false) => $"REVOKE TEMPORARY ON DATABASE {Db} FROM alias_app",
        _ => throw new ArgumentOutOfRangeException(nameof(privilege), privilege, "Unknown database privilege."),
    };

    private static string ParameterGrant(string privilege, bool grant) => (privilege, grant) switch
    {
        ("SET", true) => "GRANT SET ON PARAMETER session_replication_role TO alias_app",
        ("SET", false) => "REVOKE SET ON PARAMETER session_replication_role FROM alias_app",
        ("ALTER SYSTEM", true) => "GRANT ALTER SYSTEM ON PARAMETER session_replication_role TO alias_app",
        ("ALTER SYSTEM", false) => "REVOKE ALTER SYSTEM ON PARAMETER session_replication_role FROM alias_app",
        _ => throw new ArgumentOutOfRangeException(nameof(privilege), privilege, "Unknown parameter privilege."),
    };

    private async Task<string> AssertRefusesToStartAsync(string appConnectionString, string token)
    {
        var host = new CrmHost(appConnectionString);
        Exception? failure;
        try
        {
            failure = Record.Exception(() => host.Server);
        }
        finally
        {
            try
            {
                await host.DisposeAsync();
            }
            catch (Exception ex) when (ex is InvalidOperationException or AggregateException or ObjectDisposedException)
            {
                // Disposing a host that never started may throw; the start result is what is asserted.
            }
        }

        Assert.True(failure is not null, $"the host started although '{token}' is violated");
        var messages = Messages(failure);
        Assert.Contains(token, messages, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_db.Passwords.App, messages, StringComparison.Ordinal);
        Assert.DoesNotContain(_db.Passwords.Migrator, messages, StringComparison.Ordinal);
        return messages;
    }

    private static string Messages(Exception exception)
    {
        var text = new StringBuilder();
        var pending = new Stack<Exception>();
        pending.Push(exception);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            text.AppendLine(current.Message);
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    pending.Push(inner);
                }
            }
            else if (current.InnerException is { } inner)
            {
                pending.Push(inner);
            }
        }

        return text.ToString();
    }
}
