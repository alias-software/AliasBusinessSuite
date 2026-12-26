using System.Text.Json;
using Alias.Core.AspNetCore.Idempotency;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Alias.Core.Tests;

/// <summary>
/// Backend unit tests of the idempotency request rules (T05 brief item 5). The empty header is tested here because the
/// in-memory <c>TestServer</c> drops empty request headers before the host sees them, unlike Kestrel.
/// </summary>
public sealed class IdempotencyRequestTests
{
    private static readonly RouteValueDictionary NoRouteValues = new();

    [Theory(DisplayName = "AT-M1-04 T05 an Idempotency-Key header that is empty or not visible ASCII is invalid")]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a b")]
    [InlineData("cl\u00e9")]
    [InlineData("a\u007f")]
    public void InvalidKeyIsRefused(string value)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[IdempotencyEndpointExtensions.HeaderName] = value;

        Assert.False(IdempotencyEndpointExtensions.TryReadKey(context.Request, out var key));
        Assert.Null(key);
    }

    [Fact(DisplayName = "AT-M1-04 T05 an absent Idempotency-Key header is valid and gives no key")]
    public void AbsentKeyIsAccepted()
    {
        Assert.True(IdempotencyEndpointExtensions.TryReadKey(new DefaultHttpContext().Request, out var key));
        Assert.Null(key);
    }

    [Fact(DisplayName = "AT-M1-20 T05 the fingerprint ignores member order at every depth and keeps array order")]
    public void NestedMembersAreSorted()
    {
        Assert.Equal(Fingerprint("""{"a":{"x":1,"y":[1,2]},"b":null}"""), Fingerprint("""{"b":null,"a":{"y":[1,2],"x":1}}"""));
        Assert.NotEqual(Fingerprint("""{"a":[1,2]}"""), Fingerprint("""{"a":[2,1]}"""));
    }

    [Fact(DisplayName = "AT-M1-20 T05 the fingerprint covers the method, the route template and the route values")]
    public void RouteIsPartOfTheFingerprint()
    {
        var one = new RouteValueDictionary();
        one["id"] = "1";
        var two = new RouteValueDictionary();
        two["id"] = "2";
        var fingerprints = new[]
        {
            RequestFingerprint.Compute("POST", "/a/{id}", one, null),
            RequestFingerprint.Compute("PUT", "/a/{id}", one, null),
            RequestFingerprint.Compute("POST", "/b/{id}", one, null),
            RequestFingerprint.Compute("POST", "/a/{id}", two, null)
        };

        Assert.Equal(4, fingerprints.Select(f => Convert.ToHexString(f!)).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact(DisplayName = "AT-M1-20 T05 a body with an unpaired surrogate escape has no fingerprint (malformed body)")]
    public void UndecodableStringHasNoFingerprint()
    {
        Assert.Null(Fingerprint("""{"extra":"\uD800"}"""));
    }

    private static byte[]? Fingerprint(string json)
    {
        using var document = JsonDocument.Parse(json);
        return RequestFingerprint.Compute("POST", "/accounts", NoRouteValues, document.RootElement);
    }
}
