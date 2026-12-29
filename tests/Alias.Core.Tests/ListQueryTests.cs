using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Companies;
using Alias.Core.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.Tests;

/// <summary>The shared readers of list parameters (CRM shared rules §9): paging, search, sort.</summary>
public sealed class ListQueryTests
{
    private static readonly SortOrders<Row> Sorts = new(
        "name",
        SortKey<Row>.By("name", static r => r.Name),
        SortKey<Row>.By("size", static r => r.Size));

    [Theory(DisplayName = "M2 F1 paging defaults, limits and errors, in the order page then pageSize")]
    [InlineData("", 1, 25, "")]
    [InlineData("?page=3&pageSize=100", 3, 100, "")]
    [InlineData("?page=100000", 100_000, 25, "")]
    [InlineData("?page=100001", null, null, "page")]
    [InlineData("?page=0&pageSize=0", null, null, "page,pageSize")]
    [InlineData("?page=-1", null, null, "page")]
    [InlineData("?page=1&page=2", null, null, "page")]
    [InlineData("?page=abc&pageSize=101", null, null, "page,pageSize")]
    [InlineData("?page=99999999999", null, null, "page")]
    [InlineData("?page=", null, null, "page")]
    public void ReadsPaging(string query, int? page, int? pageSize, string errorFields)
    {
        var errors = new List<ProblemFieldError>();

        var request = new ListPaging("Rows").Read(Query(query), errors);

        Assert.Equal(errorFields, string.Join(',', errors.Select(e => e.Field)));
        if (page is not null)
        {
            Assert.Equal(new PageRequest(page.Value, pageSize!.Value), request);
        }
    }

    [Fact(DisplayName = "M2 F1 the documented limits of a list are the ones it reads with")]
    public void DocumentsPaging()
    {
        var bounded = new ListPaging("Events", 50);
        var unbounded = new ListPaging("Accounts", maxPage: int.MaxValue);

        Assert.Equal(ListPaging.StandardMaxPage, bounded.PageParameter.Maximum);
        Assert.Equal(50, bounded.PageSizeParameter.Default);
        Assert.Equal("Events per page.", bounded.PageSizeParameter.Description);
        Assert.Null(unbounded.PageParameter.Maximum);
        var errors = new List<ProblemFieldError>();
        Assert.Equal(int.MaxValue, unbounded.Read(Query("?page=2147483647"), errors).Page);
        Assert.Empty(errors);
    }

    [Theory(DisplayName = "M2 F1 a LIKE pattern takes the user's wildcards and escape characters literally")]
    [InlineData("a", "%a%")]
    [InlineData("50%_\\", "%50\\%\\_\\\\%")]
    public void EscapesLike(string text, string pattern)
    {
        Assert.Equal(pattern, LikePattern.Contains(text));
    }

    [Fact(DisplayName = "M2 F1 a search is trimmed, and read as typed, in NFC and normalised")]
    public void ReadsSearch()
    {
        var errors = new List<ProblemFieldError>();

        var term = SearchTerm.Read(Query("?search=" + Uri.EscapeDataString("  E\u0301t\u00E9 ")), errors);

        Assert.Empty(errors);
        Assert.Equal("E\u0301t\u00E9", term.Typed);
        Assert.Equal("\u00C9t\u00E9", term.Nfc);
        Assert.Equal("ete", term.Normalized);
        Assert.True(SearchTerm.Read(Query("?search=%20"), errors).IsEmpty);
    }

    [Theory(DisplayName = "M2 F1 a search with a control character or more than 100 characters is one error on search")]
    [InlineData("a\u0000", 1, "validation.invalid_characters")]
    [InlineData("a\nb", 1, "validation.invalid_characters")]
    [InlineData("x", 101, "validation.max_length")]
    public void RefusesSearch(string text, int times, string key)
    {
        var errors = new List<ProblemFieldError>();
        var typed = string.Concat(Enumerable.Repeat(text, times));

        SearchTerm.Read(Query("?search=" + Uri.EscapeDataString(typed)), errors);

        var error = Assert.Single(errors);
        Assert.Equal("search", error.Field);
        Assert.Equal(key, error.MessageKey);
    }

    [Theory(DisplayName = "M2 F1 a sort orders by the named key, then by id in the same direction")]
    [InlineData("", "ORDER BY r.\"Name\", r.\"Id\"")]
    [InlineData("?sort=size", "ORDER BY r.\"Size\", r.\"Id\"")]
    [InlineData("?sort=-size", "ORDER BY r.\"Size\" DESC, r.\"Id\" DESC")]
    public void OrdersRows(string query, string expected)
    {
        using var db = new RowContext();
        var errors = new List<ProblemFieldError>();

        var sql = Sorts.Read(Query(query), errors)(db.Rows).ToQueryString();

        Assert.Empty(errors);
        Assert.EndsWith(expected, sql, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "M2 F1 an unknown, empty, repeated or differently cased sort is refused")]
    [InlineData("?sort=companyId")]
    [InlineData("?sort=")]
    [InlineData("?sort=-")]
    [InlineData("?sort=--name")]
    [InlineData("?sort=Name")]
    [InlineData("?sort=name&sort=size")]
    public void RefusesSort(string query)
    {
        var errors = new List<ProblemFieldError>();

        Sorts.Read(Query(query), errors);

        Assert.Equal(new ProblemFieldError("sort", RecordMessageKeys.ValidationSort), Assert.Single(errors));
    }

    [Fact(DisplayName = "M2 F1 the sort parameter documents every accepted value, and an undeclared default is refused")]
    public void DocumentsSort()
    {
        Assert.Equal(new[] { "name", "-name", "size", "-size" }, Sorts.QueryParameter.Allowed);
        Assert.Throws<ArgumentException>(() => new SortOrders<Row>("other", SortKey<Row>.By("name", static r => r.Name)));
    }

    [Fact(DisplayName = "M2 F1 rule violations become field errors with their limit, and a rule without a message fails at start")]
    public void MapsRules()
    {
        var messages = new RuleMessages<Rule>(
            new RuleMessage<Rule>(Rule.Required, "validation.required"),
            new RuleMessage<Rule>(Rule.Max, "validation.max_length", "max"));

        var errors = messages.ToErrors([new Violation("name", Rule.Required, null), new Violation("code", Rule.Max, 30)]);

        Assert.Equal(new[] { "name", "code" }, errors.Select(e => e.Field));
        Assert.Null(errors[0].Params);
        Assert.Equal(30, errors[1].Params!["max"]);
        Assert.Throws<InvalidOperationException>(() => messages.ToErrors([new Violation("code", Rule.Max, null)]));
        Assert.Throws<ArgumentException>(() => new RuleMessages<Rule>(new RuleMessage<Rule>(Rule.Required, "validation.required")));
    }

    private static QueryCollection Query(string text) => new(QueryHelpers.ParseQuery(text));

    private enum Rule
    {
        Required,
        Max,
    }

    private sealed record Violation(string Field, Rule Rule, int? Limit) : IRuleViolation<Rule>;

    private sealed class Row : ICompanyOwned
    {
        public Guid Id { get; set; }

        public Guid CompanyId { get; set; }

        public string Name { get; set; } = string.Empty;

        public int Size { get; set; }
    }

    /// <summary>Only translates queries; never connects.</summary>
    private sealed class RowContext : DbContext
    {
        public DbSet<Row> Rows => Set<Row>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseNpgsql("Host=unused");
    }
}
