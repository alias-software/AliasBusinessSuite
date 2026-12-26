using Alias.Connect.Runtime;

namespace Alias.Connect.Tests;

/// <summary>The binding of an <c>env:</c> credential reference to its connection (T06a review F5).</summary>
public sealed class CredentialBindingRuleTests
{
    private static readonly Guid Connection = Guid.Parse("019ad000-0000-7000-8000-0000000000ab");

    [Fact(DisplayName = "AT-M1-11 F5 a connection's own reference names its id in upper-case hexadecimal and passes the env allow-list")]
    public void OwnReferenceIsAllowed()
    {
        var reference = CredentialBinding.EnvironmentReference(Connection);

        Assert.Equal("env:ALIAS_ERP_019AD0000000700080000000000000AB_CREDENTIAL", reference);
        Assert.True(CredentialBinding.IsAllowed(Connection, reference));
        Assert.True(CredentialResolver.IsAllowedEnvironmentVariable(reference["env:".Length..]));
    }

    [Theory(DisplayName = "AT-M1-11 F5 any other env reference is refused, however close to the connection's own")]
    [InlineData("env:ALIAS_ERP_019AD0000000700080000000000000AC_CREDENTIAL")]
    [InlineData("env:ALIAS_ERP_019ad0000000700080000000000000ab_CREDENTIAL")]
    [InlineData("env:ALIAS_ERP_019AD0000000700080000000000000AB_CREDENTIAL_2")]
    [InlineData("env:ALIAS_ERP_019AD0000000700080000000000000AB_CREDENTIAL\n")]
    [InlineData("env: ALIAS_ERP_019AD0000000700080000000000000AB_CREDENTIAL")]
    [InlineData("env:ALIAS_MOCK_ERP_CREDENTIAL")]
    [InlineData("env:")]
    public void OtherReferencesAreRefused(string reference)
    {
        Assert.False(CredentialBinding.IsAllowed(Connection, reference));
    }
}
