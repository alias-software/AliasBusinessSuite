using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>A started host, a signed-in client with its antiforgery token, the user and the active company.</summary>
internal sealed class ApiSession : IAsyncDisposable
{
    public ApiSession(CrmHost host, ApiClient client, TestUser user, Guid company)
    {
        Host = host;
        Client = client;
        User = user;
        Company = company;
    }

    public CrmHost Host { get; }

    public ApiClient Client { get; }

    public TestUser User { get; }

    public Guid Company { get; }

    /// <summary>A new company, a user in it whose role has exactly <paramref name="permissions"/>, a host and a signed-in client.</summary>
    public static async Task<ApiSession> StartAsync(
        PostgresFixture db,
        string[] permissions,
        Action<IServiceCollection>? testServices = null,
        IReadOnlyDictionary<string, string>? settings = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        var company = await TestData.CompanyAsync(db.App());
        var role = await AuthData.RoleAsync(db.App(), permissions);
        var user = await AuthData.UserAsync(db.App(), (company, role));
        var host = new CrmHost(db.App(), testServices, settings);
        var client = host.NewClient();
        await client.StartSessionAsync(user);
        return new ApiSession(host, client, user, company);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Host.DisposeAsync();
    }
}
