using Alias.Crm.IntegrationTests.Accounts;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Modules;

/// <summary>Accounts keep the contract of every CRM object.</summary>
public sealed class AccountModuleTests : ModuleContractTests
{
    private const string Email = "contact@atlas.example";

    private const string Phone = "+212 5 00 00 00 00";

    public AccountModuleTests(PostgresFixture db)
        : base(db, Accounts())
    {
    }

    private static ModuleDescriptor Accounts() => new(
        AccountsContract.Accounts,
        AccountsContract.ReadPermission,
        AccountsContract.CreatePermission,
        AccountsContract.CreatedAction,
        "crm.account",
        [Email, Phone],
        static (_, _) => Task.FromResult(AccountsApi.Body().With("email", Email).With("phone", Phone)),
        static (app, company) => AccountsApi.SeedAccountAsync(app, company, "Compte existant"),
        AccountsApi.AccountCountAsync);
}
