using Alias.Core.Domain;

namespace Alias.Core.Audit;

/// <summary>One audited field of <typeparamref name="TEntity"/>: its name in <c>changes</c>, its class and its value.</summary>
public sealed record AuditField<TEntity>(string Name, AuditFieldClassification Classification, Func<TEntity, object?> Read)
    where TEntity : class;

/// <summary>The audited values of an entity at one moment, taken with <see cref="AuditFields{TEntity}.Snapshot"/>.</summary>
public sealed class AuditSnapshot<TEntity>
    where TEntity : class
{
    internal AuditSnapshot(IReadOnlyList<object?> values)
    {
        Values = values;
    }

    internal IReadOnlyList<object?> Values { get; }
}

/// <summary>
/// The one declaration of the audited fields of an entity and of their classification (CRM shared rules §4, review gate #2
/// G2-04). Every writer of the entity reads it (API service, ERP port), and so will the erasure of personal data, so they
/// cannot disagree. It also builds the field changes of an audit event.
/// </summary>
public sealed class AuditFields<TEntity>
    where TEntity : class
{
    private readonly AuditField<TEntity>[] _fields;

    private readonly Dictionary<string, AuditFieldClassification> _classifications = new(StringComparer.Ordinal);

    public AuditFields(params AuditField<TEntity>[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        _fields = [.. fields];
        foreach (var field in _fields)
        {
            if (!_classifications.TryAdd(field.Name, field.Classification))
            {
                throw new ArgumentException($"Audit field '{field.Name}' is declared more than once.", nameof(fields));
            }
        }
    }

    /// <summary>Every declared field, in the order of the audit event.</summary>
    public IReadOnlyList<AuditField<TEntity>> All => _fields;

    /// <summary>The class of a declared field; an undeclared name throws, so that it cannot be audited as plain by mistake.</summary>
    public AuditFieldClassification ClassificationOf(string field) =>
        _classifications.TryGetValue(field, out var classification)
            ? classification
            : throw new ArgumentException($"'{field}' is not a declared audit field of {typeof(TEntity).Name}.", nameof(field));

    /// <summary>The changes of a creation: every field that has a value.</summary>
    public IReadOnlyList<AuditFieldChange> Created(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return _fields
            .Select(field => new AuditFieldChange(field.Name, null, field.Read(entity), field.Classification))
            .Where(static change => change.After is not null)
            .ToList();
    }

    /// <summary>The values before an update: take it before the first change of <paramref name="entity"/>.</summary>
    public AuditSnapshot<TEntity> Snapshot(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return new AuditSnapshot<TEntity>(_fields.Select(field => field.Read(entity)).ToList());
    }

    /// <summary>Only the fields whose value differs from <paramref name="before"/>; empty = nothing to save and to audit.</summary>
    public IReadOnlyList<AuditFieldChange> Changed(AuditSnapshot<TEntity> before, TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(entity);
        return _fields
            .Select((field, index) => new AuditFieldChange(field.Name, before.Values[index], field.Read(entity), field.Classification))
            .Where(static change => !Equals(change.Before, change.After))
            .ToList();
    }
}
