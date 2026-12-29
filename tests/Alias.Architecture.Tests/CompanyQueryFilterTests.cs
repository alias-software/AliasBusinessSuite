using System.Linq.Expressions;
using Alias.Core.Companies;
using Alias.Crm.Host.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Alias.Architecture.Tests;

/// <summary>
/// AT-M1-16 architecture rule (ADR-0004 §3, T04 brief item 6): every <see cref="ICompanyOwned"/> entity of every module
/// model of the CRM product database has a global query filter, or is on the two-item allow-list (Membership and
/// MembershipRole are read across companies by the company-context resolution; open question 4, they keep the write
/// guard). The models are built from the product's own module list; no database connection is opened.
/// </summary>
public sealed class CompanyQueryFilterTests
{
    /// <summary>Same list as the integration tests' <c>AuditContract.QueryFilterAllowList</c>. Changing it needs a security review.</summary>
    private static readonly string[] AllowList = { "Alias.Core.Identity.Membership", "Alias.Core.Identity.MembershipRole" };

    /// <summary>Every company-owned entity mapped in M1 (guards against a vacuous pass if a model is not inspected).</summary>
    private static readonly string[] ExpectedCompanyOwned =
    {
        "Alias.Connect.Runtime.Persistence.Connection",
        "Alias.Connect.Runtime.Persistence.DeadLetter",
        "Alias.Connect.Runtime.Persistence.ExternalLink",
        "Alias.Connect.Runtime.Persistence.SyncRun",
        "Alias.Connect.Runtime.Persistence.SyncWatermark",
        "Alias.Core.AspNetCore.Idempotency.IdempotencyRecord",
        "Alias.Core.Identity.Membership",
        "Alias.Core.Identity.MembershipRole",
        "Alias.Crm.Accounts.Account",
    };

    /// <summary>
    /// Entities with a company id that are not company-owned, each with its reason. Adding one needs a security review.
    /// <list type="bullet">
    /// <item><c>AuditEvent</c>: the company is null for tenant-level events and may name a company that does not exist (a denied
    /// request); the runtime role reads it only through the company-filtered view (ADR-0006).</item>
    /// </list>
    /// </summary>
    private static readonly string[] NotOwnedAllowList = { "Alias.Core.Audit.AuditEvent" };

    private static readonly string[] ExpectedProbes = { nameof(FilterProbe), nameof(OwnerlessProbe), nameof(RenamedProbe) };

    /// <summary>Only used to build the models: no connection is opened, so no credentials are needed.</summary>
    private const string ModelOnlyConnectionString = "Host=model-only.invalid;Database=model_only;Username=model_only";

    [Fact(DisplayName = "AT-M1-16 architecture every ICompanyOwned entity has a company query filter or is on the two-item allow-list")]
    public void EveryCompanyOwnedEntityHasQueryFilterOrIsAllowListed()
    {
        var owned = CompanyOwnedEntities();

        var violations = owned
            .Where(e => !AllowList.Contains(e.Name, StringComparer.Ordinal) && !e.HasFilter)
            .Select(e => $"{e.Module}: {e.Name} has no query filter")
            .ToList();

        Assert.Empty(violations);
    }

    [Fact(DisplayName = "AT-M1-16 architecture the company-owned entity inventory and the allow-list are complete and not stale")]
    public void InventoryAndAllowListAreCurrent()
    {
        var owned = CompanyOwnedEntities();

        Assert.Equal(ExpectedCompanyOwned, owned.Select(e => e.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Equal(2, AllowList.Length);
        Assert.All(AllowList, name => Assert.Contains(owned, e => e.Name == name));
    }

    [Fact(DisplayName = "G2-07 architecture every mapped entity with a company id is ICompanyOwned or is on the reasoned allow-list")]
    public void EveryEntityWithACompanyIdIsCompanyOwned()
    {
        var found = new List<string>();
        foreach (var module in CrmDatabase.Modules)
        {
            using var context = module.CreateContext(ModelOnlyConnectionString);
            found.AddRange(NotCompanyOwned(context.Model));
        }

        // Equal, not "no more than": an entry that is no longer needed fails too.
        Assert.Equal(NotOwnedAllowList, found.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact(DisplayName = "G2-07 architecture the check finds a company id that is a property, a shadow property or only a column name")]
    public void CompanyIdCheckDetectsEveryForm()
    {
        var builder = new ModelBuilder();
        builder.Entity<OwnerlessProbe>().Property(e => e.CompanyId);
        builder.Entity<FilterProbe>().Property<Guid?>("CompanyId");
        builder.Entity<RenamedProbe>().Property(e => e.Owner).HasColumnName("company_id");
        builder.Entity<UnrelatedProbe>().Property(e => e.Owner);

        var found = NotCompanyOwned(builder.Model).Select(name => name[(name.LastIndexOf('+') + 1)..]);

        Assert.Equal(ExpectedProbes, found.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Mapped entities with a company id (CLR or shadow property <c>CompanyId</c>, or column <c>company_id</c>) that the company
    /// filter and the write guard do not know, because they are not <see cref="ICompanyOwned"/>.
    /// </summary>
    private static List<string> NotCompanyOwned(IReadOnlyModel model) =>
        model.GetEntityTypes()
            .Where(entity => !typeof(ICompanyOwned).IsAssignableFrom(entity.ClrType))
            .Where(entity => entity.GetProperties().Any(static property =>
                property.Name == nameof(ICompanyOwned.CompanyId)
                || property.FindAnnotation(RelationalAnnotationNames.ColumnName)?.Value is "company_id"))
            .Select(entity => entity.ClrType.FullName!)
            .ToList();

    private static List<(string Module, string Name, bool HasFilter)> CompanyOwnedEntities()
    {
        var result = new List<(string Module, string Name, bool HasFilter)>();
        foreach (var module in CrmDatabase.Modules)
        {
            using var context = module.CreateContext(ModelOnlyConnectionString);
            foreach (var entity in context.Model.GetEntityTypes().Where(e => typeof(ICompanyOwned).IsAssignableFrom(e.ClrType)))
            {
                result.Add((module.Name, entity.ClrType.FullName!, HasQueryFilter(entity)));
            }
        }

        return result;
    }

    /// <summary>
    /// True when the entity (or a base type) has a company filter (code review round 2 N-3): a lambda that compares the
    /// entity's own <c>CompanyId</c> with the context's <c>ScopedCompanyId</c> and also reads <c>CompanyScopeEnforced</c>,
    /// not merely any filter (a soft-delete filter alone does not count).
    /// </summary>
    private static bool HasQueryFilter(IReadOnlyEntityType entity) =>
        entity.GetDeclaredQueryFilters().Any(filter => filter.Expression is { } expression && IsCompanyFilter(expression))
        || (entity.BaseType is { } baseType && HasQueryFilter(baseType));

    private static bool IsCompanyFilter(LambdaExpression filter)
    {
        var members = new MemberCollector();
        members.Visit(filter.Body);
        var parameter = filter.Parameters.Single();
        var comparesOwnCompanyId = members.Members.Any(m =>
            m.Member.Name == nameof(ICompanyOwned.CompanyId) && m.Expression == parameter);
        var readsScope = members.Members.Any(m => m.Member.Name == "ScopedCompanyId" && m.Expression is ConstantExpression);
        var readsEnforcement = members.Members.Any(m => m.Member.Name == "CompanyScopeEnforced" && m.Expression is ConstantExpression);
        return comparesOwnCompanyId && readsScope && readsEnforcement;
    }

    [Fact(DisplayName = "AT-M1-16 architecture N-3 the filter check recognises the company filter and rejects an unrelated filter")]
    public void FilterCheckRecognisesTheCompanyFilterOnly()
    {
        Expression<Func<FilterProbe, bool>> unrelated = e => e.Name != null;
        Assert.False(IsCompanyFilter(unrelated));
        Assert.All(
            CompanyOwnedEntities().Where(e => !AllowList.Contains(e.Name, StringComparer.Ordinal)),
            e => Assert.True(e.HasFilter, $"{e.Module}: {e.Name} has no company filter"));
    }

    /// <summary>Type of the negative-control filter lambda.</summary>
    private sealed class FilterProbe
    {
        public string? Name { get; set; }
    }

    /// <summary>The mistake the check is for: a company id without the interface.</summary>
    private sealed class OwnerlessProbe
    {
        public Guid CompanyId { get; set; }
    }

    private sealed class RenamedProbe
    {
        public Guid Owner { get; set; }
    }

    private sealed class UnrelatedProbe
    {
        public Guid Owner { get; set; }
    }

    private sealed class MemberCollector : ExpressionVisitor
    {
        public List<MemberExpression> Members { get; } = new();

        protected override Expression VisitMember(MemberExpression node)
        {
            Members.Add(node);
            return base.VisitMember(node);
        }
    }
}
