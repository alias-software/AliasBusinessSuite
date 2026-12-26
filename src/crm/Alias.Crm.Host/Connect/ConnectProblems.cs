using Alias.Core.AspNetCore.Security;

namespace Alias.Crm.Host.Connect;

/// <summary>Problem slugs of the Connect endpoints, added to <see cref="ProblemSlugs"/>.</summary>
public static class ConnectProblemSlugs
{
    public const string SyncAlreadyRunning = "sync-already-running";

    public const string ConnectionDisabled = "connection-disabled";

    public const string SyncUnavailable = "sync-unavailable";
}

/// <summary>Message keys of the Connect endpoints, added to <see cref="MessageKeys"/>.</summary>
public static class ConnectMessageKeys
{
    public const string SyncAlreadyRunning = "connect.sync.already_running";

    public const string ConnectionDisabled = "connect.connection.disabled";

    public const string SyncUnavailable = "connect.sync.unavailable";

    public const string SyncObjectUnsupported = "connect.sync.object_unsupported";
}

/// <summary>Problem responses of the Connect endpoints.</summary>
internal static class ConnectProblems
{
    public const string ActiveRunIdMember = "activeRunId";

    /// <summary>Seconds a client waits before it retries an unavailable start.</summary>
    private const string RetryAfterSeconds = "5";

    /// <summary>409 with the id of the run that holds the lease.</summary>
    public static IResult SyncAlreadyRunning(Guid activeRunId)
    {
        var extensions = new Dictionary<string, object?>(StringComparer.Ordinal);
        extensions["messageKey"] = ConnectMessageKeys.SyncAlreadyRunning;
        extensions[ActiveRunIdMember] = activeRunId;
        return TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "A sync of this connection is already running.",
            type: Problems.TypePrefix + ConnectProblemSlugs.SyncAlreadyRunning,
            extensions: extensions);
    }

    public static IResult ConnectionDisabled() =>
        Problems.Create(
            StatusCodes.Status409Conflict,
            ConnectProblemSlugs.ConnectionDisabled,
            "The connection is disabled.",
            ConnectMessageKeys.ConnectionDisabled);

    /// <summary>503 with <c>Retry-After</c>: no run was started, and the same request may be sent again.</summary>
    public static IResult SyncUnavailable(HttpContext http)
    {
        http.Response.Headers.RetryAfter = RetryAfterSeconds;
        return Problems.Create(
            StatusCodes.Status503ServiceUnavailable,
            ConnectProblemSlugs.SyncUnavailable,
            "The sync could not be started in time.",
            ConnectMessageKeys.SyncUnavailable);
    }
}
