namespace Alias.Core.Domain;

/// <summary>A broken rule of an object's rules class. Value-free: the camelCase field path, the rule and its limit, if any.</summary>
public interface IRuleViolation<TRule>
    where TRule : struct, Enum
{
    string Field { get; }

    TRule Rule { get; }

    int? Limit { get; }
}
