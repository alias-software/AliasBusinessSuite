using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Problem slugs of versioned records. Apart from <see cref="ProblemSlugs"/> because no endpoint sends them yet: the first host
/// that does adds this class to the lists of its OpenAPI document.
/// </summary>
public static class RecordProblemSlugs
{
    public const string StaleVersion = "stale-version";
}

/// <summary>Message keys of versioned records and sorted lists; see <see cref="RecordProblemSlugs"/>.</summary>
public static class RecordMessageKeys
{
    public const string StaleVersion = "resource.stale_version";

    public const string ValidationMissingMember = "validation.missing_member";

    public const string ValidationSort = "validation.sort";
}

/// <summary>Problem responses of versioned records (CRM shared rules §6).</summary>
public static class RecordProblems
{
    /// <summary>409: the record was changed by someone else since the caller read it.</summary>
    public static IResult StaleVersion() =>
        Problems.Create(
            StatusCodes.Status409Conflict,
            RecordProblemSlugs.StaleVersion,
            "The record was changed by someone else.",
            RecordMessageKeys.StaleVersion);
}
