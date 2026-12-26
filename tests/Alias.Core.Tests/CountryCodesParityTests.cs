using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Alias.Core.Tests;

/// <summary>
/// T05 brief item 3: the ISO 3166-1 alpha-2 list hard-coded in <c>Alias.Core.Domain</c> equals, as a set, the web client's
/// <c>web/packages/api-client/src/countries.ts</c> (parsed here), has the 249 assigned codes (EH included, user-assigned
/// and reserved codes excluded) and does not depend on the current culture. The production type is read by reflection
/// until it exists (QA may not edit <c>src/</c>); expected surface:
/// <c>public static class Alias.Core.Domain.CountryCodes { IReadOnlyCollection&lt;string&gt; Assigned { get; }
/// bool IsAssigned(string? code); }</c>.
/// </summary>
public sealed partial class CountryCodesParityTests
{
    private const string TypeName = "Alias.Core.Domain.CountryCodes";

    private const int AssignedCount = 249;

    [Fact(DisplayName = "AT-M1-04 T05 the server ISO 3166-1 list equals the web countries.ts list as a set")]
    public void ServerListEqualsWebList()
    {
        var web = WebCountryCodes();
        Assert.Equal(AssignedCount, web.Count);

        var server = ServerCountryCodes();

        Assert.Equal(server.Count, server.Distinct(StringComparer.Ordinal).Count());
        var missing = web.Except(server, StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var extra = server.Except(web, StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToList();
        Assert.True(
            missing.Count == 0 && extra.Count == 0,
            $"server list differs from countries.ts: missing [{string.Join(" ", missing)}], extra [{string.Join(" ", extra)}]");
    }

    [Fact(DisplayName = "AT-M1-04 T05 the server list has the 249 assigned upper-case alpha-2 codes")]
    public void ServerListHas249Codes()
    {
        var server = ServerCountryCodes();

        Assert.Equal(AssignedCount, server.Count);
        Assert.All(server, code => Assert.Matches(Alpha2(), code));
    }

    [Theory(DisplayName = "AT-M1-04 T05 IsAssigned accepts assigned codes, EH included")]
    [InlineData("MA")]
    [InlineData("EH")]
    [InlineData("FR")]
    [InlineData("AX")]
    [InlineData("BQ")]
    [InlineData("SS")]
    [InlineData("ZW")]
    public void AssignedCodesAreAccepted(string code)
    {
        Assert.True(IsAssigned(code), code + " should be assigned");
    }

    [Theory(DisplayName = "AT-M1-04 T05 IsAssigned rejects unassigned, user-assigned, reserved, lower-case and malformed codes")]
    [InlineData("XX")]
    [InlineData("XK")]
    [InlineData("ZZ")]
    [InlineData("UK")]
    [InlineData("EU")]
    [InlineData("AN")]
    [InlineData("ma")]
    [InlineData("Ma")]
    [InlineData("M")]
    [InlineData("MAR")]
    [InlineData("")]
    [InlineData(" MA")]
    [InlineData(null)]
    public void OtherCodesAreRejected(string? code)
    {
        Assert.False(IsAssigned(code), (code ?? "null") + " should not be assigned");
    }

    [Fact(DisplayName = "AT-M1-04 T05 the list does not depend on the current culture (tr-TR)")]
    public void ListIgnoresCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            Assert.True(IsAssigned("IT"));
            Assert.True(IsAssigned("CI"));
            Assert.Equal(AssignedCount, ServerCountryCodes().Count);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact(DisplayName = "AT-M1-04 T05 the countries.ts parser self-test reads codes from the array only")]
    public void ParserReadsTheArrayOnly()
    {
        const string Source = """
            /** "AA BB" in a comment is not a code. */
            export const countryCodes: readonly string[] = [
              "AD AE",
              "ZW",
            ]
              .join(" ")
              .split(" ");
            const other = ["QQ"];
            """;

        Assert.Equal("AD AE ZW", string.Join(" ", Parse(Source)));
    }

    private static List<string> WebCountryCodes()
    {
        var path = Path.Combine(RepositoryRoot(), "web", "packages", "api-client", "src", "countries.ts");
        Assert.True(File.Exists(path), "countries.ts not found at " + path);
        return Parse(File.ReadAllText(path));
    }

    /// <summary>The codes of the <c>countryCodes</c> array literal: space-separated strings, joined.</summary>
    private static List<string> Parse(string source)
    {
        var start = source.IndexOf("countryCodes", StringComparison.Ordinal);
        Assert.True(start >= 0, "no countryCodes declaration");
        var open = source.IndexOf("= [", start, StringComparison.Ordinal);
        var close = source.IndexOf(']', open);
        Assert.True(open > 0 && close > open, "countryCodes array literal not found");
        var body = source[(open + 3)..close];
        return StringLiteral().Matches(body)
            .SelectMany(m => m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToList();
    }

    private static List<string> ServerCountryCodes()
    {
        var property = ServerType().GetProperty("Assigned", BindingFlags.Public | BindingFlags.Static);
        Assert.True(property is not null, $"T05 contract: {TypeName}.Assigned is missing");
        var value = property!.GetValue(null);
        Assert.True(value is IEnumerable, $"T05 contract: {TypeName}.Assigned must be a collection of strings");
        return ((IEnumerable)value!).Cast<string>().ToList();
    }

    private static bool IsAssigned(string? code)
    {
        var method = ServerType().GetMethod("IsAssigned", BindingFlags.Public | BindingFlags.Static, new[] { typeof(string) });
        Assert.True(method is not null && method.ReturnType == typeof(bool), $"T05 contract: bool {TypeName}.IsAssigned(string?) is missing");
        return (bool)method!.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, new object?[] { code }, CultureInfo.InvariantCulture)!;
    }

    private static Type ServerType()
    {
        var type = typeof(Alias.Core.Domain.AssemblyMarker).Assembly.GetType(TypeName);
        Assert.True(type is not null, $"T05 contract: type {TypeName} is missing from Alias.Core.Domain");
        return type!;
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AliasBusinessSuite.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new FileNotFoundException("AliasBusinessSuite.slnx not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex("\"([A-Z ]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex StringLiteral();

    [GeneratedRegex("^[A-Z]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex Alpha2();
}
