using System.Diagnostics;
using System.Net;
using System.Text;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-18 (host-startup part, T02 follow-up — MANDATORY): on its <c>alias_app</c> connection the host asserts
/// <c>current_user = 'alias_app'</c>, not superuser, not owner of module objects, <c>session_replication_role = origin</c>,
/// <c>row_security = on</c>, the default <c>search_path</c> (<c>"$user", public</c>), no preset <c>app.*</c> /
/// <c>alias.*</c> setting, and no UPDATE/DELETE/TRUNCATE on <c>core.audit_events</c>; otherwise it refuses to start.
/// Each condition is produced for real on a dedicated database (role-in-database settings, grants, ownership) and
/// reset afterwards. T03 contract: the start fails with an exception whose message chain contains the token of every
/// violated condition (asserted below); the process exits non-zero.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class HostStartupSafetyTests
{
    private const string Db = DedicatedDatabase.Startup;

    private readonly PostgresFixture _db;

    public HostStartupSafetyTests(PostgresFixture db)
    {
        _db = db;
    }

    public enum Connection
    {
        Migrator,
        AuditReader,
        Superuser,
    }

    [Fact(DisplayName = "AT-M1-18 host starts on a correctly provisioned alias_app connection (control)")]
    public async Task HostStartsOnSafeAppConnection()
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await using var host = new CrmHost(_db.App(Db));
        using var client = host.NewClient();

        using var live = await client.SendAsync(HttpMethod.Get, "/health/live");

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    [Theory(DisplayName = "AT-M1-18 host refuses to start when its connection is not alias_app (migrator owner audit reader superuser)")]
    [InlineData(Connection.Migrator, "current_user")]
    [InlineData(Connection.AuditReader, "current_user")]
    [InlineData(Connection.Superuser, "superuser")]
    public async Task HostRefusesNonAppConnection(Connection connection, string token)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        var connectionString = connection switch
        {
            Connection.Migrator => _db.Migrator(Db),
            Connection.AuditReader => _db.AuditReader(Db),
            _ => _db.Admin(Db),
        };

        await AssertRefusesToStartAsync(connectionString, token);
    }

    [Fact(DisplayName = "AT-M1-18 host refuses to start without an alias_app connection string")]
    public async Task HostRefusesMissingConnectionString()
    {
        await AssertRefusesToStartAsync(null, "AliasApp");
    }

    [Theory(DisplayName = "AT-M1-18 host refuses to start when a session setting is preset on the alias_app connection")]
    [InlineData(
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup SET session_replication_role = replica",
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup RESET ALL",
        "session_replication_role")]
    [InlineData(
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup SET row_security = off",
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup RESET ALL",
        "row_security")]
    [InlineData(
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup SET search_path = public, core",
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup RESET ALL",
        "search_path")]
    [InlineData(
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup SET app.company_id = '019ad000-0000-7000-8000-00000000a71a'",
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup RESET ALL",
        "app.company_id")]
    [InlineData(
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup SET alias.tenant = 'probe'",
        "ALTER ROLE alias_app IN DATABASE alias_test_t03_startup RESET ALL",
        "alias.tenant")]
    [InlineData(
        "ALTER DATABASE alias_test_t03_startup SET app.audit_tenant_events = 'on'",
        "ALTER DATABASE alias_test_t03_startup RESET ALL",
        "app.audit_tenant_events")]
    public async Task HostRefusesPresetSessionSetting(string presetSql, string resetSql, string token)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Admin(Db), presetSql);
        try
        {
            await AssertRefusesToStartAsync(_db.App(Db), token);
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), resetSql);
        }
    }

    [Theory(DisplayName = "AT-M1-18 host refuses to start when alias_app may modify core.audit_events")]
    [InlineData("GRANT UPDATE ON core.audit_events TO alias_app", "REVOKE UPDATE ON core.audit_events FROM alias_app")]
    [InlineData("GRANT DELETE ON core.audit_events TO alias_app", "REVOKE DELETE ON core.audit_events FROM alias_app")]
    [InlineData("GRANT TRUNCATE ON core.audit_events TO alias_app", "REVOKE TRUNCATE ON core.audit_events FROM alias_app")]
    public async Task HostRefusesAuditModificationPrivilege(string grantSql, string revokeSql)
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Migrator(Db), grantSql);
        try
        {
            await AssertRefusesToStartAsync(_db.App(Db), "core.audit_events");
        }
        finally
        {
            await Sql.ExecAsync(_db.Migrator(Db), revokeSql);
        }
    }

    [Fact(DisplayName = "AT-M1-18 host refuses to start when alias_app is a superuser")]
    public async Task HostRefusesSuperuserAppRole()
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);

        // Cluster-global change: safe only because this collection runs alone, and always reverted.
        await Sql.ExecAsync(_db.Admin(Db), "ALTER ROLE alias_app SUPERUSER");
        try
        {
            await AssertRefusesToStartAsync(_db.App(Db), "superuser");
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), "ALTER ROLE alias_app NOSUPERUSER");
        }
    }

    [Fact(DisplayName = "AT-M1-18 host refuses to start when alias_app owns a relation in a module schema")]
    public async Task HostRefusesAppRoleOwningModuleRelation()
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        await Sql.ExecAsync(_db.Admin(Db), "CREATE TABLE crm.t03_owner_probe (id integer)");
        await Sql.ExecAsync(_db.Admin(Db), "ALTER TABLE crm.t03_owner_probe OWNER TO alias_app");
        try
        {
            await AssertRefusesToStartAsync(_db.App(Db), "owner");
        }
        finally
        {
            await Sql.ExecAsync(_db.Admin(Db), "DROP TABLE crm.t03_owner_probe");
        }
    }

    [Fact(DisplayName = "AT-M1-18 host process exits non-zero and logs the reason when connected as the migrator")]
    public async Task HostProcessExitsNonZeroWhenConnectedAsMigrator()
    {
        await DedicatedDatabase.EnsureAsync(_db, Db);
        var hostDll = Path.Combine(AppContext.BaseDirectory, "Alias.Crm.Host.dll");
        Assert.True(File.Exists(hostDll), hostDll);
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } muxer ? muxer : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        start.ArgumentList.Add(hostDll);
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("ConnectionStrings__", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(key);
        }

        start.Environment["ConnectionStrings__AliasApp"] = _db.Migrator(Db);
        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";

        using var process = new Process { StartInfo = start };
        var output = new StringBuilder();
        process.OutputDataReceived += (_, e) => Append(output, e.Data);
        process.ErrorDataReceived += (_, e) => Append(output, e.Data);
        Assert.True(process.Start());
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var exited = true;
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            exited = false;
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        }

        process.WaitForExit(); // flushes the asynchronous output readers
        var log = Snapshot(output);
        Assert.True(exited, "the host kept running while connected as alias_migrator:\n" + log);
        Assert.NotEqual(0, process.ExitCode);
        Assert.Contains("current_user", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_db.Passwords.Migrator, log, StringComparison.Ordinal);
    }

    private async Task AssertRefusesToStartAsync(string? appConnectionString, string token)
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
        Assert.DoesNotContain(_db.Passwords.AuditReader, messages, StringComparison.Ordinal);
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

    private static void Append(StringBuilder output, string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (output)
        {
            output.AppendLine(line);
        }
    }

    private static string Snapshot(StringBuilder output)
    {
        lock (output)
        {
            return output.ToString();
        }
    }
}
