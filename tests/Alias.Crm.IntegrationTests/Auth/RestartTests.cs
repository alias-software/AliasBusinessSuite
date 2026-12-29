using System.Net;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// AT-M1-21: Data Protection keys are persisted in <c>core.data_protection_keys</c>, so a restarted host (a new host
/// instance on the same database) accepts the existing session cookie and antiforgery token.
/// </summary>
public sealed class RestartTests
{
    private readonly PostgresFixture _db;

    public RestartTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-21 after a host restart the existing session cookie and antiforgery token remain valid")]
    public async Task RestartKeepsSessionAndAntiforgeryToken()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var manager = await AuthData.RoleAsync(_db.App(), "core.users.manage");
        var reader = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var admin = await AuthData.UserAsync(_db.App(), (company, manager));
        var target = await AuthData.UserAsync(_db.App(), (company, reader));

        var browser = await SessionFromFirstInstanceAsync(_db.App(), admin);

        await using var restarted = new CrmHost(_db.App());
        using var client = restarted.NewClient();
        client.ImportSession(browser);

        using (var me = await client.MeAsync())
        {
            using var json = await Api.AssertOkJsonAsync(me);
            Assert.Equal(admin.Id, json.RootElement.GetProperty("user").GetProperty("id").GetGuid());
        }

        // The antiforgery token issued by the first instance is accepted on state-changing requests.
        using (var revoke = await client.RevokeSessionsAsync(target.Id, company))
        {
            Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        }

        using (var logout = await client.LogoutAsync())
        {
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        }

        Assert.True(await Sql.ScalarAsync<long>(_db.App(), "SELECT count(*) FROM core.data_protection_keys") >= 1);
    }

    /// <summary>Logs in on a first host instance, fetches the antiforgery token, then stops that instance.</summary>
    internal static async Task<BrowserState> SessionFromFirstInstanceAsync(string app, TestUser user)
    {
        await using var first = new CrmHost(app);
        using var original = first.NewClient();
        await original.StartSessionAsync(user);
        using (var me = await original.MeAsync())
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }

        // Keep only the browser state (cookies + token); the client and host of the first instance are disposed.
        return original.ExportSession();
    }
}

/// <summary>
/// AT-M1-21 (key ring location): the key ring lives only in the database. Uses its own database because it deletes the
/// keys; non-parallel collection because creating that database provisions the cluster-global roles.
/// </summary>
[Collection(SharedProvisioning.Name)]
public sealed class KeyRingPersistenceTests
{
    private readonly PostgresFixture _db;

    public KeyRingPersistenceTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-21 the key ring is persisted only in core.data_protection_keys under a fixed application name")]
    public async Task KeyRingIsPersistedOnlyInDatabase()
    {
        await DedicatedDatabase.EnsureAsync(_db, DedicatedDatabase.KeyRing);
        var app = _db.App(DedicatedDatabase.KeyRing);
        var company = await TestData.CompanyAsync(app);
        var reader = await AuthData.RoleAsync(app, "crm.accounts.read");
        var user = await AuthData.UserAsync(app, (company, reader));

        string discriminator;
        var browser = await RestartTests.SessionFromFirstInstanceAsync(app, user);
        Assert.True(await Sql.ScalarAsync<long>(app, "SELECT count(*) FROM core.data_protection_keys") >= 1);

        await using (var second = new CrmHost(app))
        {
            var name = second.Services.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator;
            var contentRoot = second.Services.GetRequiredService<IHostEnvironment>().ContentRootPath;
            Assert.False(string.IsNullOrWhiteSpace(name), "Data Protection application name must be set explicitly");
            Assert.DoesNotContain(contentRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), name, StringComparison.OrdinalIgnoreCase);
            discriminator = name;
            using var client = second.NewClient();
            client.ImportSession(browser);
            using var me = await client.MeAsync();
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }

        // Without the database keys the cookie can no longer be read: no host-local copy of the key ring exists.
        await Sql.ExecAsync(_db.Admin(DedicatedDatabase.KeyRing), "DELETE FROM core.data_protection_keys");
        await using var third = new CrmHost(app);
        Assert.Equal(
            discriminator,
            third.Services.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);
        using var after = third.NewClient();
        after.ImportSession(browser);
        using var rejected = await after.MeAsync();
        using var problem = await Api.AssertProblemAsync(rejected, AuthContract.Problems.Unauthenticated);
    }
}
