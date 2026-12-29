using System.Collections;
using System.Globalization;
using System.Reflection;

namespace Alias.Crm.Tests.Accounts;

/// <summary>Account values as the tests write them (mirrors <c>Alias.Crm.Accounts.AccountInput</c>).</summary>
public sealed record RulesInput(
    string? Name,
    string? Code = null,
    string? Ice = null,
    string? Email = null,
    string? Phone = null,
    string? City = null,
    string? CountryCode = null);

/// <summary>One violation as the tests read it: field path, rule name (<c>AccountRule</c> member) and limit.</summary>
public sealed record RulesViolation(string Field, string Rule, int? Limit);

/// <summary>
/// T05 contract of the shared account rules (T05 brief item 2; <c>tests/Alias.Crm.IntegrationTests/Auth/AccountsContract.cs</c>),
/// called by reflection so that the tests compile before the backend adds the types (QA may not edit <c>src/</c>). Expected
/// production surface, in <c>Alias.Crm</c>:
/// <code>
/// namespace Alias.Crm.Accounts;
/// public sealed record AccountInput(string? Name, string? Code = null, string? Ice = null, string? Email = null,
///     string? Phone = null, string? City = null, string? CountryCode = null);
/// public enum AccountRule { Required, MinLength, MaxLength, Ice, Email, CountryCode, InvalidCharacters }
/// public sealed record AccountRuleViolation(string Field, AccountRule Rule, int? Limit = null);
/// public static class AccountRules
/// {
///     public static AccountInput Normalize(AccountInput input);
///     public static IReadOnlyList&lt;AccountRuleViolation&gt; Validate(AccountInput normalized);
/// }
/// </code>
/// Field paths are the camelCase API names (<c>name</c>, <c>code</c>, <c>ice</c>, <c>email</c>, <c>phone</c>,
/// <c>city</c>, <c>countryCode</c>). Once the types exist, these calls may be replaced by direct calls.
/// </summary>
internal static class AccountRulesContract
{
    public const string RulesType = "Alias.Crm.Accounts.AccountRules";

    public const string InputType = "Alias.Crm.Accounts.AccountInput";

    private static readonly string[] Members = { "Name", "Code", "Ice", "Email", "Phone", "City", "CountryCode" };

    private static Assembly Crm => typeof(Alias.Crm.AssemblyMarker).Assembly;

    public static RulesInput Normalize(RulesInput input)
    {
        var result = Invoke("Normalize", ToProduction(input));
        Assert.NotNull(result);
        return FromProduction(result);
    }

    public static IReadOnlyList<RulesViolation> Validate(RulesInput input)
    {
        var result = Invoke("Validate", ToProduction(input));
        Assert.True(result is IEnumerable, "T05 contract: AccountRules.Validate must return a list of violations");
        var violations = new List<RulesViolation>();
        foreach (var violation in (IEnumerable)result!)
        {
            var type = violation.GetType();
            violations.Add(new RulesViolation(
                (string)Property(type, "Field").GetValue(violation)!,
                Property(type, "Rule").GetValue(violation)!.ToString()!,
                (int?)Property(type, "Limit").GetValue(violation)));
        }

        return violations;
    }

    private static object? Invoke(string name, object input)
    {
        var rules = Crm.GetType(RulesType);
        Assert.True(rules is not null, $"T05 contract: type {RulesType} is missing from Alias.Crm");
        var method = rules!.GetMethod(name, BindingFlags.Public | BindingFlags.Static, new[] { input.GetType() });
        Assert.True(method is not null, $"T05 contract: {RulesType}.{name}({InputType}) is missing");
        return method!.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, new[] { input }, CultureInfo.InvariantCulture);
    }

    private static object ToProduction(RulesInput input)
    {
        var type = Crm.GetType(InputType);
        Assert.True(type is not null, $"T05 contract: type {InputType} is missing from Alias.Crm");
        var constructor = type!.GetConstructor(Enumerable.Repeat(typeof(string), Members.Length).ToArray());
        Assert.True(constructor is not null, $"T05 contract: {InputType} needs a constructor of {Members.Length} strings ({string.Join(", ", Members)})");
        var values = new object?[] { input.Name, input.Code, input.Ice, input.Email, input.Phone, input.City, input.CountryCode };
        return constructor!.Invoke(BindingFlags.DoNotWrapExceptions, binder: null, values, CultureInfo.InvariantCulture);
    }

    private static RulesInput FromProduction(object value)
    {
        var type = value.GetType();
        string? Get(string member) => (string?)Property(type, member).GetValue(value);
        return new RulesInput(Get("Name"), Get("Code"), Get("Ice"), Get("Email"), Get("Phone"), Get("City"), Get("CountryCode"));
    }

    private static PropertyInfo Property(Type type, string name)
    {
        var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        Assert.True(property is not null, $"T05 contract: {type.FullName}.{name} is missing");
        return property!;
    }
}
