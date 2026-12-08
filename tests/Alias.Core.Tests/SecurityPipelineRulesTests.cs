using Alias.Core.AspNetCore.Security;

namespace Alias.Core.Tests;

/// <summary>Review round 1: antiforgery method allow-list (S-06) and problem slugs for framework problems (M-02).</summary>
public sealed class SecurityPipelineRulesTests
{
    [Theory]
    [InlineData("GET", true)]
    [InlineData("HEAD", true)]
    [InlineData("OPTIONS", true)]
    [InlineData("TRACE", true)]
    [InlineData("POST", false)]
    [InlineData("PUT", false)]
    [InlineData("PATCH", false)]
    [InlineData("DELETE", false)]
    [InlineData("PROPFIND", false)]
    [InlineData("MERGE", false)]
    public void OnlySafeMethodsSkipAntiforgery(string method, bool skipped)
    {
        Assert.Equal(skipped, AntiforgeryValidationMiddleware.IsSafe(method));
    }

    [Theory]
    [InlineData(400, "bad-request")]
    [InlineData(401, "unauthenticated")]
    [InlineData(403, "forbidden")]
    [InlineData(404, "not-found")]
    [InlineData(405, "method-not-allowed")]
    [InlineData(415, "unsupported-media-type")]
    [InlineData(429, "rate-limited")]
    [InlineData(500, "internal-error")]
    public void FrameworkProblemsGetASlugByStatus(int status, string slug)
    {
        Assert.Equal(slug, Problems.SlugForStatus(status));
    }
}
