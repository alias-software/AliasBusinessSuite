namespace Alias.Core.AspNetCore.Persistence.Database;

/// <summary>The three PostgreSQL roles of a product database (ADR-0006). Names are fixed; passwords are deployment secrets.</summary>
public static class DatabaseRoles
{
    /// <summary>Owns schemas and tables, runs DDL. Used only by the migration bundle at deploy time.</summary>
    public const string Migrator = "alias_migrator";

    /// <summary>The running product host: DML on business tables, INSERT-only on audit (+ SELECT via the filtered view).</summary>
    public const string App = "alias_app";

    /// <summary>Audit export / support tooling: SELECT on <c>core.audit_events</c> only.</summary>
    public const string AuditReader = "alias_audit_reader";
}

/// <summary>Passwords for <see cref="DatabaseRoleProvisioner"/>. Supplied by the environment or user-secrets, never the repository.</summary>
public sealed record DatabaseRolePasswords(string Migrator, string App, string AuditReader);
