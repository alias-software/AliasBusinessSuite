using Alias.Core.AspNetCore.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Http;

/// <summary>
/// The paging rules of one list (ADR-0008, CRM shared rules §9): query parameters <c>page</c> and <c>pageSize</c>. Every list has
/// one, used both to read a request and to document it, so the two cannot differ.
/// </summary>
public sealed class ListPaging
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    /// <summary>The largest page number of a list, unless it says otherwise.</summary>
    public const int StandardMaxPage = 100_000;

    private readonly int _defaultPageSize;

    private readonly int _maxPage;

    private readonly string _items;

    /// <param name="items">What the list holds, for the documentation, e.g. <c>Accounts</c>.</param>
    /// <param name="defaultPageSize">Items per page when the request does not say.</param>
    /// <param name="maxPage">Largest page number; <see cref="int.MaxValue"/> = no limit is documented.</param>
    public ListPaging(string items, int defaultPageSize = DefaultPageSize, int maxPage = StandardMaxPage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(items);
        ArgumentOutOfRangeException.ThrowIfLessThan(defaultPageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(defaultPageSize, MaxPageSize);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPage, 1);
        _items = items;
        _defaultPageSize = defaultPageSize;
        _maxPage = maxPage;
    }

    /// <summary>Metadata of the <c>page</c> parameter.</summary>
    public QueryParameterMetadata PageParameter =>
        new("page", true, "Page number, from 1.") { Minimum = 1, Maximum = _maxPage == int.MaxValue ? null : _maxPage, Default = 1 };

    /// <summary>Metadata of the <c>pageSize</c> parameter.</summary>
    public QueryParameterMetadata PageSizeParameter =>
        new("pageSize", true, _items + " per page.") { Minimum = 1, Maximum = MaxPageSize, Default = _defaultPageSize };

    /// <summary>
    /// The requested page. Adds an error on <c>page</c> or <c>pageSize</c>, in this order, for a repeated, non-numeric or
    /// out-of-range value; the result is then not usable.
    /// </summary>
    public PageRequest Read(IQueryCollection query, ICollection<ProblemFieldError> errors)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(errors);
        if (!QueryValues.TryReadInt(query, "page", 1, out var page) || page < 1 || page > _maxPage)
        {
            errors.Add(new ProblemFieldError("page", MessageKeys.ValidationPage));
        }

        if (!QueryValues.TryReadInt(query, "pageSize", _defaultPageSize, out var pageSize) || pageSize < 1 || pageSize > MaxPageSize)
        {
            errors.Add(new ProblemFieldError("pageSize", MessageKeys.ValidationPageSize));
        }

        return new PageRequest(page, pageSize);
    }
}

/// <summary>A page to read, checked by <see cref="ListPaging.Read"/>.</summary>
public sealed record PageRequest(int Page, int PageSize)
{
    /// <summary>
    /// Reads the page: <paramref name="visible"/> is the filtered query, whose rows are all counted; <paramref name="shape"/> orders
    /// it completely (the id last) and may project it. A page past the end is empty, with the true count.
    /// </summary>
    public async Task<PageResponse<T>> ReadAsync<TSource, T>(
        IQueryable<TSource> visible,
        Func<IQueryable<TSource>, IQueryable<T>> shape,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(visible);
        ArgumentNullException.ThrowIfNull(shape);
        var totalCount = await visible.CountAsync(cancellationToken).ConfigureAwait(false);

        // 64-bit: a very large page number is just a page past the end, not an overflow.
        var offset = (Page - 1L) * PageSize;
        var items = offset >= totalCount
            ? new List<T>()
            : await shape(visible).Skip((int)offset).Take(PageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PageResponse<T>(items, Page, PageSize, totalCount);
    }
}

/// <summary>A page of any list, as the API returns it. The OpenAPI document names it after its items (<c>AccountPage</c>).</summary>
public sealed record PageResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    /// <summary>The same page with every item converted.</summary>
    public PageResponse<TOther> Map<TOther>(Func<T, TOther> convert) =>
        new(Items.Select(convert).ToList(), Page, PageSize, TotalCount);
}
