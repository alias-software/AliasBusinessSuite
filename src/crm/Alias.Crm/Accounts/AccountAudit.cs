using Alias.Core.Audit;
using Alias.Core.Domain;

namespace Alias.Crm.Accounts;

/// <summary>What the audit trail calls an account, its actions and its fields; read by the accounts API and the ERP port.</summary>
public static class AccountAudit
{
    public const string ObjectType = "crm.account";

    public const string CreatedAction = "crm.account.created";

    public const string UpdatedAction = "crm.account.updated";

    /// <summary>The fields, named after their columns. The only place that says which account fields are personal data.</summary>
    public static AuditFields<Account> Fields { get; } = new(
        new AuditField<Account>("name", AuditFieldClassification.Plain, static a => a.Name),
        new AuditField<Account>("code", AuditFieldClassification.Plain, static a => a.Code),
        new AuditField<Account>("ice", AuditFieldClassification.Plain, static a => a.Ice),
        new AuditField<Account>("email", AuditFieldClassification.Personal, static a => a.Email),
        new AuditField<Account>("phone", AuditFieldClassification.Personal, static a => a.Phone),
        new AuditField<Account>("city", AuditFieldClassification.Plain, static a => a.City),
        new AuditField<Account>("country_code", AuditFieldClassification.Plain, static a => a.CountryCode));
}
