using Alias.Core.AspNetCore.Security;
using Microsoft.AspNetCore.Http;

namespace Alias.Crm;

/// <summary>Problem slugs owned by the CRM product, added to <see cref="ProblemSlugs"/>.</summary>
public static class CrmProblemSlugs
{
    public const string DuplicateCode = "duplicate-code";
}

/// <summary>Message keys owned by the CRM product, added to <see cref="MessageKeys"/>.</summary>
public static class CrmMessageKeys
{
    public const string AccountCodeDuplicate = "crm.accounts.code_duplicate";

    public const string ValidationIce = "validation.ice";
}

/// <summary>Problem responses owned by the CRM product.</summary>
internal static class CrmProblems
{
    /// <summary>409: the account code is already used in the active company; also a field error on <c>code</c>.</summary>
    public static IResult DuplicateCode() =>
        Problems.Create(
            StatusCodes.Status409Conflict,
            CrmProblemSlugs.DuplicateCode,
            "The account code is already used in this company.",
            CrmMessageKeys.AccountCodeDuplicate,
            new[] { new ProblemFieldError("code", CrmMessageKeys.AccountCodeDuplicate) });
}
