using System.Text.Json;
using Alias.Connect.Adapters.Mock;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// T06a security review F5 (T06b brief item 5): a connection resolves its own credential only. Every refused reference below
/// names a variable that exists, passes the T06a allow-list and holds the credential the mock ERP expects, so only the
/// binding can refuse it.
/// </summary>
public sealed class CredentialBindingTests
{
    private readonly PostgresFixture _db;

    public CredentialBindingTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "AT-M1-11 F5 a credential reference bound to another connection, another company or no connection fails the run without calling the ERP")]
    [InlineData("same company")]
    [InlineData("other company")]
    [InlineData("unbound")]
    public async Task ReferenceOfAnotherConnectionIsRefused(string owner)
    {
        await using var s = await ConnectSession.StartAsync(_db);
        var connection = await s.ConnectionAsync();
        string variable;
        switch (owner)
        {
            case "same company":
                var sibling = await s.ConnectionAsync();
                variable = ConnectContract.CredentialVariable(sibling);
                Assert.Equal("succeeded", ConnectApi.Status((await s.RunOkAsync(sibling)).Run)); // the value is usable by its owner

                // New ERP codes: the accounts just created hold the old ones, which would refuse every record of the final
                // run (conflict:code) and say nothing about the credential.
                foreach (var customer in s.Erp.Customers)
                {
                    s.Erp.Change(customer.ExternalId, MockErp.Fields.Code, "F5-" + customer.ExternalId, customer.ChangedAt);
                }

                break;
            case "other company":
                var companyB = await TestData.CompanyAsync(_db.App());
                variable = ConnectContract.CredentialVariable(await s.ConnectionAsync(companyId: companyB));
                break;
            default:
                variable = "ALIAS_T06B_ERP_" + Guid.NewGuid().ToString("N").ToUpperInvariant();
                s.SetVariable(variable, s.Data.Credential);
                break;
        }

        await s.SetReferenceAsync(connection, "env:" + variable);
        var calls = s.Erp.CallCount;

        var (run, text) = await s.RunOkAsync(connection);

        Assert.Equal("failed", ConnectApi.Status(run));
        Assert.Contains("credential reference", run.GetProperty("errorSummary").GetString(), StringComparison.Ordinal);
        Assert.Equal(calls, s.Erp.CallCount);
        Assert.Equal(0, ConnectApi.Counter(run, "read"));
        foreach (var secret in new[] { s.Data.Credential, JsonEncodedText.Encode(s.Data.Credential).ToString() })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, s.Logs.AllText, StringComparison.Ordinal);
        }

        // Its own reference still works.
        await s.SetReferenceAsync(connection, ConnectContract.CredentialReference(connection));
        var (own, _) = await s.RunOkAsync(connection);
        Assert.Equal("succeeded", ConnectApi.Status(own));
        Assert.Equal(s.Erp.Customers.Count, ConnectApi.Counter(own, "created"));
    }
}
