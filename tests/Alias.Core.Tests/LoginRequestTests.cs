using Alias.Core.AspNetCore.Endpoints;

namespace Alias.Core.Tests;

/// <summary>
/// T03 review round 3 follow-up R3-3 (implemented in T04): the login request record must not print its password, so a log
/// line, debugger display or exception message built from <c>ToString()</c> cannot leak it.
/// </summary>
public sealed class LoginRequestTests
{
    [Fact(DisplayName = "AT-M1-01 R3-3 LoginRequest.ToString does not contain the password")]
    public void ToStringDoesNotContainThePassword()
    {
        // Built at runtime (synthetic, random tail) so that no credential-like literal sits in the source.
        var tail = Guid.NewGuid().ToString("N")[..8];
        var synthetic = string.Concat("Mot-de-passe-", "synthetique-T04-", tail);
        var request = new LoginRequest("t04.user@demo.alias.example", synthetic);

        var text = request.ToString();

        Assert.DoesNotContain(synthetic, text, StringComparison.Ordinal);
        Assert.DoesNotContain(tail, text, StringComparison.Ordinal);
    }
}
