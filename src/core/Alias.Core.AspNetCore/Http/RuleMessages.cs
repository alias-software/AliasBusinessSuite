using Alias.Core.AspNetCore.Security;
using Alias.Core.Domain;

namespace Alias.Core.AspNetCore.Http;

/// <summary>
/// How one rule is reported: its message key and, for a rule with a limit, the name of the parameter that carries it.
/// </summary>
public sealed record RuleMessage<TRule>(TRule Rule, string MessageKey, string? LimitName = null)
    where TRule : struct, Enum;

/// <summary>
/// Turns the violations of a rules class into the field errors of a validation problem. Pure rules stay free of HTTP; each
/// module declares one table. A rule without a message fails when the table is built, not on the first bad request.
/// </summary>
public sealed class RuleMessages<TRule>
    where TRule : struct, Enum
{
    private readonly Dictionary<TRule, RuleMessage<TRule>> _messages;

    public RuleMessages(params RuleMessage<TRule>[] messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        _messages = messages.ToDictionary(static message => message.Rule);
        var missing = Enum.GetValues<TRule>().Where(rule => !_messages.ContainsKey(rule)).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException("Rules without a message: " + string.Join(", ", missing) + ".", nameof(messages));
        }
    }

    public ProblemFieldError[] ToErrors(IEnumerable<IRuleViolation<TRule>> violations)
    {
        ArgumentNullException.ThrowIfNull(violations);
        return violations.Select(ToError).ToArray();
    }

    private ProblemFieldError ToError(IRuleViolation<TRule> violation)
    {
        var message = _messages[violation.Rule];
        if (message.LimitName is not { } name)
        {
            return new ProblemFieldError(violation.Field, message.MessageKey);
        }

        var limit = violation.Limit ?? throw new InvalidOperationException($"The rule {violation.Rule} needs a limit.");
        return ProblemFieldError.WithParameter(violation.Field, message.MessageKey, name, limit);
    }
}
