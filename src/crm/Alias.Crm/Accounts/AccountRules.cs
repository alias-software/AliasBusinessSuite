using System.Text.RegularExpressions;
using Alias.Core.Domain;

namespace Alias.Crm.Accounts;

/// <summary>The account values a caller supplies (API body or ERP record); everything else is server-managed.</summary>
public sealed record AccountInput(
    string? Name,
    string? Code = null,
    string? Ice = null,
    string? Email = null,
    string? Phone = null,
    string? City = null,
    string? CountryCode = null)
{
    /// <summary>Prints no value: e-mail and phone are personal data and must not reach a log line.</summary>
    public override string ToString() => "AccountInput { [redacted] }";
}

/// <summary>A rule of M1 §3 (D-10).</summary>
public enum AccountRule
{
    Required,
    MinLength,
    MaxLength,
    Ice,
    Email,
    CountryCode,
    InvalidCharacters,
}

/// <summary>A broken rule. Value-free: the camelCase field path, the rule and its limit when it has one.</summary>
public sealed record AccountRuleViolation(string Field, AccountRule Rule, int? Limit = null);

/// <summary>
/// The account rules of M1 §3 (D-10), shared by the accounts API and the Connect upsert port (T06a review L-4), so that both
/// accept exactly the same accounts. Pure code: no EF, no HTTP. Lengths are counted in Unicode code points, as the
/// database does.
/// </summary>
public static partial class AccountRules
{
    public const int NameMin = 2;

    public const int NameMax = 200;

    public const int CodeMax = 30;

    public const int IceLength = 15;

    public const int EmailMax = 254;

    public const int PhoneMax = 30;

    public const int CityMax = 100;

    public const string DefaultCountry = CountryCodes.Morocco;

    /// <summary>Trims every value; a blank value becomes null; the country is upper-cased, <see cref="DefaultCountry"/> when missing.</summary>
    public static AccountInput Normalize(AccountInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new AccountInput(
            NormalizeText(input.Name),
            NormalizeText(input.Code),
            NormalizeText(input.Ice),
            NormalizeText(input.Email),
            NormalizeText(input.Phone),
            NormalizeText(input.City),
            NormalizeCountry(input.CountryCode));
    }

    /// <summary>One value of <see cref="Normalize"/> (any field but the country).</summary>
    public static string? NormalizeText(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The country of <see cref="Normalize"/>: trimmed, upper-cased (invariant culture), defaulted.</summary>
    public static string NormalizeCountry(string? value) => NormalizeText(value)?.ToUpperInvariant() ?? DefaultCountry;

    /// <summary>Checks normalised values; at most one violation per field, in field order. Empty when valid.</summary>
    public static IReadOnlyList<AccountRuleViolation> Validate(AccountInput normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        var violations = new List<AccountRuleViolation>();
        if (string.IsNullOrWhiteSpace(normalized.Name))
        {
            violations.Add(new AccountRuleViolation("name", AccountRule.Required));
        }
        else if (!AddTextViolation(violations, "name", normalized.Name, NameMax)
            && UnicodeText.CountCodePoints(normalized.Name) < NameMin)
        {
            violations.Add(new AccountRuleViolation("name", AccountRule.MinLength, NameMin));
        }

        AddTextViolation(violations, "code", normalized.Code, CodeMax);
        if (!AddTextViolation(violations, "ice", normalized.Ice, null) && normalized.Ice is { } ice && !IsIce(ice))
        {
            violations.Add(new AccountRuleViolation("ice", AccountRule.Ice));
        }

        // The length is checked before the pattern, so the pattern only ever runs on a short value.
        if (!AddTextViolation(violations, "email", normalized.Email, EmailMax)
            && normalized.Email is { } email
            && !EmailPattern().IsMatch(email))
        {
            violations.Add(new AccountRuleViolation("email", AccountRule.Email));
        }

        AddTextViolation(violations, "phone", normalized.Phone, PhoneMax);
        AddTextViolation(violations, "city", normalized.City, CityMax);
        if (!AddTextViolation(violations, "countryCode", normalized.CountryCode, null) && !CountryCodes.IsAssigned(normalized.CountryCode))
        {
            violations.Add(new AccountRuleViolation("countryCode", AccountRule.CountryCode));
        }

        return violations;
    }

    /// <summary>Adds the character or maximum-length violation of an optional value; true when one was added.</summary>
    private static bool AddTextViolation(List<AccountRuleViolation> violations, string field, string? value, int? max)
    {
        if (value is null)
        {
            return false;
        }

        if (UnicodeText.HasControlOrInvalidCharacter(value))
        {
            violations.Add(new AccountRuleViolation(field, AccountRule.InvalidCharacters));
            return true;
        }

        if (max is { } limit && UnicodeText.CountCodePoints(value) > limit)
        {
            violations.Add(new AccountRuleViolation(field, AccountRule.MaxLength, limit));
            return true;
        }

        return false;
    }

    /// <summary>Exactly 15 ASCII digits (<c>^[0-9]{15}$</c>): Arabic-Indic and full-width digits are not accepted.</summary>
    private static bool IsIce(string value) => value.Length == IceLength && value.All(char.IsAsciiDigit);

    /// <summary>Same pattern as the web client.</summary>
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EmailPattern();
}
