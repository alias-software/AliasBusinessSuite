using Alias.Connect.Abstractions.Profiles;
using Alias.Core.Domain;
using Alias.Crm.Accounts;

namespace Alias.Crm.Tests.Accounts;

/// <summary>G2-04: one declaration of the account's personal fields, for the accounts API and for the ERP port.</summary>
public sealed class AccountAuditTests
{
    private static readonly string[] Personal = { "email", "phone" };

    [Fact(DisplayName = "G2-04 unit e-mail and phone are the personal fields of an account")]
    public void PersonalFields()
    {
        var declared = AccountAudit.Fields.All
            .Where(static field => field.Classification == AuditFieldClassification.Personal)
            .Select(static field => field.Name);

        Assert.Equal(Personal, declared);
    }

    [Fact(DisplayName = "G2-04 unit every field that the ERP can write is declared")]
    public void EveryErpFieldIsDeclared()
    {
        // The same names, in the same number: a new ERP field needs its line in the declaration.
        Assert.Equal(Enum.GetValues<AccountField>().Length, AccountAudit.Fields.All.Count);
        foreach (var field in Enum.GetNames<AccountField>())
        {
            Assert.Contains(AccountAudit.Fields.All, declared => declared.Name.Replace("_", string.Empty, StringComparison.Ordinal)
                .Equals(field, StringComparison.OrdinalIgnoreCase));
        }
    }
}
