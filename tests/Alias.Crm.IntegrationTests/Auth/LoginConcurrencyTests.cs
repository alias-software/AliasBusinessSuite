using System.Net;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// Review round 1 H-01: parallel wrong-password logins on one account. Identity's optimistic concurrency on the user row
/// must not turn an attempt into a 500 or lose its denied audit row (the audit writer persists only its own row), and every
/// failure is counted (reload + retry), so the account is locked out.
/// </summary>
public sealed class LoginConcurrencyTests
{
    private const int Attempts = 8;

    private readonly PostgresFixture _db;

    public LoginConcurrencyTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-01 parallel wrong-password logins on one account all get 401 and each is audited as denied")]
    public async Task ParallelWrongPasswordLoginsAreAll401AndAudited()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await AuthData.RoleAsync(_db.App(), "crm.accounts.read");
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        await using var host = new CrmHost(_db.App());
        var clients = Enumerable.Range(0, Attempts).Select(_ => host.NewClient()).ToList();
        try
        {
            var responses = await Task.WhenAll(clients.Select((client, i) => client.LoginAsync(user.UserName, "Wrong-password-" + i)));
            try
            {
                Assert.All(responses, response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }
        }
        finally
        {
            foreach (var client in clients)
            {
                client.Dispose();
            }
        }

        Assert.Equal(
            Attempts,
            await AuthData.AuditCountAsync(_db.Admin(), null, null, "denied", user.Id.ToString("D"), "core.auth.login"));

        // Every failure was counted: more than 5 attempts lock the account.
        var locked = await Sql.ScalarAsync<bool>(
            _db.App(),
            "SELECT lockout_end > now() FROM core.users WHERE id = @id",
            ("id", user.Id));
        Assert.True(locked, "the account is not locked out after parallel failed logins");
    }
}
