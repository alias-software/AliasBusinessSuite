using System.Linq.Expressions;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Companies;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Alias.Core.AspNetCore.Http;

/// <summary>One name that the <c>sort</c> parameter of a list accepts.</summary>
public sealed class SortKey<TEntity>
    where TEntity : class, ICompanyOwned
{
    private SortKey(string name, Func<IQueryable<TEntity>, bool, IQueryable<TEntity>> apply)
    {
        Name = name;
        Apply = apply;
    }

    public string Name { get; }

    internal Func<IQueryable<TEntity>, bool, IQueryable<TEntity>> Apply { get; }

    /// <summary>
    /// Sorts by <paramref name="key"/>, then by id in the same direction, so that one index (company, key, id) serves both
    /// directions and a page never depends on how PostgreSQL returns equal values.
    /// </summary>
#pragma warning disable CA1000 // A factory: it lets the compiler infer TKey, which a constructor cannot.
    public static SortKey<TEntity> By<TKey>(string name, Expression<Func<TEntity, TKey>> key)
#pragma warning restore CA1000
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(key);
        return new SortKey<TEntity>(name, (records, descending) => descending
            ? records.OrderByDescending(key).ThenByDescending(static e => EF.Property<Guid>(e, nameof(ICompanyOwned.Id)))
            : records.OrderBy(key).ThenBy(static e => EF.Property<Guid>(e, nameof(ICompanyOwned.Id))));
    }
}

/// <summary>
/// The orders of one list (CRM shared rules §9): <c>sort=name</c>, or <c>sort=-name</c> for descending, from a fixed list of names.
/// </summary>
public sealed class SortOrders<TEntity>
    where TEntity : class, ICompanyOwned
{
    private const string Parameter = "sort";

    private readonly SortKey<TEntity>[] _keys;

    private readonly string _default;

    /// <param name="defaultSort">The value used when the request has none; it may start with <c>-</c>.</param>
    /// <param name="keys">The accepted names.</param>
    public SortOrders(string defaultSort, params SortKey<TEntity>[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        _keys = [.. keys];
        _default = defaultSort;
        if (_keys.Select(static k => k.Name).Distinct(StringComparer.Ordinal).Count() != _keys.Length || Find(defaultSort) is null)
        {
            throw new ArgumentException("Sort names must be unique and include the default.", nameof(keys));
        }
    }

    /// <summary>Metadata of the parameter, with every accepted value.</summary>
    public QueryParameterMetadata QueryParameter =>
        new(Parameter, false, "Sort order; \"-\" for descending. Default: " + _default + ".")
        {
            Allowed = _keys.SelectMany(static k => new[] { k.Name, "-" + k.Name }).ToList()
        };

    /// <summary>The requested order. Anything but one accepted value adds <c>validation.sort</c> and gives the default order.</summary>
    public Func<IQueryable<TEntity>, IQueryable<TEntity>> Read(IQueryCollection query, ICollection<ProblemFieldError> errors)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(errors);
        var values = query[Parameter];
        if (values.Count == 0)
        {
            return Find(_default)!;
        }

        if (values.Count == 1 && Find(values[0]) is { } order)
        {
            return order;
        }

        errors.Add(new ProblemFieldError(Parameter, RecordMessageKeys.ValidationSort));
        return Find(_default)!;
    }

    private Func<IQueryable<TEntity>, IQueryable<TEntity>>? Find(string? value)
    {
        var descending = value?.StartsWith('-') == true;
        var name = descending ? value![1..] : value;
        return Array.Find(_keys, k => string.Equals(k.Name, name, StringComparison.Ordinal)) is { } key
            ? records => key.Apply(records, descending)
            : null;
    }
}
