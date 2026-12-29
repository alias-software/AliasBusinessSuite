using Microsoft.AspNetCore.Builder;

namespace Alias.Core.AspNetCore.Audit;

/// <summary>Endpoint metadata: the audit event that the endpoint writes when it succeeds.</summary>
public sealed class AuditActionMetadata
{
    public AuditActionMetadata(string action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        Action = action;
    }

    /// <summary>Audit action name, e.g. <c>crm.account.created</c>.</summary>
    public string Action { get; }
}

/// <summary>Declares the audit action of a state-changing endpoint (ADR-0006, review gate #2 G2-06).</summary>
public static class AuditActionEndpointExtensions
{
    /// <summary>
    /// Every endpoint that is not a GET declares the action its handler writes on success. It only declares: the handler or its
    /// service still writes the event. An architecture test refuses an endpoint without it, and a test calls each one and
    /// expects the event.
    /// </summary>
    public static RouteHandlerBuilder WithAuditAction(this RouteHandlerBuilder builder, string action)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithMetadata(new AuditActionMetadata(action));
    }
}
