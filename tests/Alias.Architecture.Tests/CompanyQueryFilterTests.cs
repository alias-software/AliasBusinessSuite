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
    /// <summary>Same list as the integration tests' <c>T04Contract.QueryFilterAllowList</c>. Changing it needs a security review.</summary>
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

    private static bool HasQueryFilter(IReadOnlyEntityType entity) =>
        entity.GetDeclaredQueryFilters().Any(filter => filter.Expression is not null)
        || (entity.BaseType is { } baseType && HasQueryFilter(baseType));
}
