using Alias.Core.AspNetCore.Persistence;
using Alias.Crm.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;

namespace Alias.Crm.Persistence;

/// <summary>
/// When two account codes are the same code (D-40): Unicode full case folding between two NFC normalisations, computed only by
/// PostgreSQL. The collations are PostgreSQL's built-in ones, so the database locale plays no part. Never compare codes
/// with .NET case rules: they are not the same.
/// </summary>
internal static class AccountCodes
{
    /// <summary>Shadow property of <see cref="Account"/> over the generated column <c>code_key</c>.</summary>
    public const string KeyProperty = "CodeKey";

    /// <summary>
    /// The generated column's expression; <see cref="Translate"/> builds the same one for a searched code. The outer
    /// normalisation is needed: folding an NFC text can give a text that is not in NFC.
    /// </summary>
    public const string KeySql = "normalize(casefold(normalize(code) COLLATE \"pg_unicode_fast\"))";

    private const string FoldCollation = "pg_unicode_fast";

    private const string KeyCollation = "C";

    private static readonly bool[] PropagatesNull = [true];

    /// <summary>
    /// The account of a company whose code is the same code as <paramref name="code"/>, as a range of one key in the order of
    /// the key: see <see cref="RecordLookups"/>, which runs it.
    /// </summary>
    public static IQueryable<Account> WithCode(this IQueryable<Account> accounts, Guid companyId, string code) =>

        // "Code != null" is the filter of the unique index: without it the index cannot answer the query.
        accounts
            .Where(a => a.CompanyId == companyId
                && a.Code != null
                && EF.Property<string>(a, KeyProperty).CompareTo(KeyOf(code)) >= 0
                && EF.Property<string>(a, KeyProperty).CompareTo(KeyOf(code)) <= 0)
            .OrderBy(a => EF.Property<string>(a, KeyProperty));

    /// <summary>The id of the company's account that has this code (D-40), or null.</summary>
    public static Task<Guid?> FindIdByCodeAsync(this CrmDbContext db, Guid companyId, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.FirstInIndexOrderAsync(db.Accounts.WithCode(companyId, code).Select(a => (Guid?)a.Id), cancellationToken);
    }

    public static void MapKeyFunction(ModelBuilder modelBuilder) =>
        modelBuilder.HasDbFunction(((Func<string, string>)KeyOf).Method).HasTranslation(Translate);

    /// <summary>The key of a code; exists only inside a query.</summary>
    private static string KeyOf(string code) => throw new InvalidOperationException("Only PostgreSQL computes the key of a code.");

    /// <summary>
    /// Ends with the column's own collation: the folding collation would otherwise apply to the comparison too, and the index
    /// could not be used.
    /// </summary>
    private static CollateExpression Translate(IReadOnlyList<SqlExpression> arguments) =>
        new(Function("normalize", Function("casefold", new CollateExpression(Function("normalize", arguments[0]), FoldCollation))), KeyCollation);

    private static SqlFunctionExpression Function(string name, SqlExpression argument) =>
        new(name, new[] { argument }, nullable: true, PropagatesNull, typeof(string), argument.TypeMapping);
}
