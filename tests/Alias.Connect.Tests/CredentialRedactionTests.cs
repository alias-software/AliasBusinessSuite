using System.Text;
using Alias.Connect.Abstractions.Credentials;
using Alias.Connect.Runtime;

namespace Alias.Connect.Tests;

/// <summary>Credential redaction (ADR-0007, threat model I2/I4) and credential reference resolution.</summary>
public sealed class CredentialRedactionTests
{
    private const string Credential = "s3cr+t/Val=ue-T06";

    [Fact(DisplayName = "AT-M1-11 redactor removes the credential in raw url encoded and base64 forms")]
    public void RedactorRemovesTheCredentialInRawUrlEncodedAndBase64Forms()
    {
        var redactor = new CredentialRedactor(new ErpCredential(Credential));
        var text = "raw " + Credential + " url " + Uri.EscapeDataString(Credential)
            + " b64 " + Convert.ToBase64String(Encoding.UTF8.GetBytes(Credential));

        var redacted = redactor.Redact(text);

        Assert.DoesNotContain(Credential, redacted, StringComparison.Ordinal);
        Assert.DoesNotContain(Uri.EscapeDataString(Credential), redacted, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(Credential)), redacted, StringComparison.Ordinal);
        Assert.Equal("raw [REDACTED] url [REDACTED] b64 [REDACTED]", redacted);
        Assert.True(redactor.Contains(text));
        Assert.False(redactor.Contains(redacted));
    }

    [Fact(DisplayName = "AT-M1-11 redactor truncates after redacting")]
    public void RedactorTruncatesAfterRedacting()
    {
        var redactor = new CredentialRedactor(new ErpCredential(Credential));
        var text = new string('x', 15) + Credential + new string('y', 100);

        var redacted = redactor.Redact(text, maxLength: 20);

        Assert.Equal(20, redacted.Length);
        Assert.StartsWith(new string('x', 15) + "[RED", redacted, StringComparison.Ordinal);
        Assert.Equal(string.Empty, redactor.Redact(null));
        Assert.Equal("nothing secret", CredentialRedactor.None.Redact("nothing secret"));
    }

    [Fact(DisplayName = "AT-M1-11 credential object never formats its value")]
    public void CredentialObjectNeverFormatsItsValue()
    {
        var credential = new ErpCredential(Credential);

        Assert.Equal("[REDACTED]", credential.ToString());
        Assert.Equal("value [REDACTED]", $"value {credential}");
        Assert.Equal(Credential, credential.Reveal());
    }

    [Theory(DisplayName = "AT-M1-11 environment credential references are limited to ALIAS ERP variables")]
    [InlineData("env:PATH")]
    [InlineData("env:ALIAS_MOCK_ERP_CREDENTIAL\n")]
    [InlineData("env:ConnectionStrings__AliasApp")]
    [InlineData("env:ALIAS_SEED_PASSWORD")]
    [InlineData("env:alias_mock_erp_credential")]
    [InlineData("env:")]
    [InlineData("ALIAS_MOCK_ERP_CREDENTIAL")]
    [InlineData("file:/etc/passwd")]
    [InlineData("unknown:ALIAS_MOCK_ERP_CREDENTIAL")]
    public async Task EnvironmentCredentialReferencesAreLimitedToAliasErpVariables(string reference)
    {
        var resolver = CredentialResolver.FromEnvironment();

        Assert.Null(await resolver.ResolveAsync(reference, TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "AT-M1-11 credential is read from an allowed environment variable")]
    public async Task CredentialIsReadFromAnAllowedEnvironmentVariable()
    {
        var name = "ALIAS_T06_ERP_" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        Environment.SetEnvironmentVariable(name, Credential);
        try
        {
            var credential = await CredentialResolver.FromEnvironment().ResolveAsync("env:" + name, TestContext.Current.CancellationToken);

            Assert.Equal(Credential, credential?.Reveal());
            Assert.True(CredentialResolver.IsAllowedEnvironmentVariable("ALIAS_MOCK_ERP_CREDENTIAL"));
            // \z, not $: a trailing newline must not pass the allow-list (review F5).
            Assert.False(CredentialResolver.IsAllowedEnvironmentVariable("ALIAS_MOCK_ERP_CREDENTIAL\n"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact(DisplayName = "AT-M1-11 additional credential schemes resolve through their lookup")]
    public async Task AdditionalCredentialSchemesResolveThroughTheirLookup()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["mock-erp"] = Credential, ["blank"] = "  " };
        var resolver = CredentialResolver.FromEnvironment().WithScheme("test", name => values.GetValueOrDefault(name));

        Assert.Equal(Credential, (await resolver.ResolveAsync("test:mock-erp", TestContext.Current.CancellationToken))?.Reveal());
        Assert.Null(await resolver.ResolveAsync("test:missing", TestContext.Current.CancellationToken));
        Assert.Null(await resolver.ResolveAsync("test:blank", TestContext.Current.CancellationToken));
    }
}
