using Alias.Core.Identity;
using Alias.Crm.IntegrationTests.Database;
using Alias.Seed;
using Microsoft.AspNetCore.Identity;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>A synthetic user created by a test; the password is generated at run time and never stored in the repo.</summary>
internal sealed record TestUser(Guid Id, string UserName, string Password);

/// <summary>
/// Synthetic identity data for the T03 tests, written directly to the database as <c>alias_app</c> (the product's
/// runtime role; T03 has no user-administration API besides revoke-sessions). Every test creates its own companies,
/// roles and users with fresh UUIDv7 ids, so tests are independent and can run in parallel.
/// </summary>
internal static class AuthData
{
    public static async Task<Guid> RoleAsync(string app, params string[] permissions)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            app,
            "INSERT INTO core.roles (id, name, created_at) VALUES (@id, @name, now())",
            ("id", id),
            ("name", "t03-role-" + id.ToString("N")));
        foreach (var permission in permissions)
        {
            await Sql.ExecAsync(
                app,
                "INSERT INTO core.role_permissions (role_id, permission) VALUES (@role, @permission)",
                ("role", id),
                ("permission", permission));
        }

        return id;
    }

    /// <summary>A user with a login-policy password and one membership per company with the given roles.</summary>
    public static async Task<TestUser> UserAsync(string app, params (Guid Company, Guid Role)[] grants)
    {
        var id = Guid.CreateVersion7();
        var userName = $"t03.{id:N}@{SyntheticSeeder.EmailDomain}";
        var password = SyntheticSeeder.GeneratePassword();
        var hash = new PasswordHasher<AliasUser>().HashPassword(new AliasUser { DisplayName = "T03" }, password);
        await Sql.ExecAsync(
            app,
            """
            INSERT INTO core.users (id, display_name, is_disabled, created_at, user_name, normalized_user_name, email,
                normalized_email, email_confirmed, password_hash, security_stamp, concurrency_stamp, phone_number_confirmed,
                two_factor_enabled, lockout_enabled, access_failed_count)
            VALUES (@id, 'Utilisateur T03 (synthétique)', false, now(), @name, upper(@name), @name, upper(@name), true,
                @hash, @stamp, @concurrency, false, false, true, 0)
            """,
            ("id", id),
            ("name", userName),
            ("hash", hash),
            ("stamp", Guid.NewGuid().ToString("N")),
            ("concurrency", Guid.NewGuid().ToString("D")));

        foreach (var (company, role) in grants)
        {
            await GrantAsync(app, id, company, role);
        }

        return new TestUser(id, userName, password);
    }

    /// <summary>Adds the role to the user's membership in the company (creating the membership if needed).</summary>
    public static async Task GrantAsync(string app, Guid userId, Guid company, Guid role)
    {
        await Sql.ExecAsync(
            app,
            """
            INSERT INTO core.memberships (id, company_id, user_id, created_at) VALUES (@id, @company, @user, now())
            ON CONFLICT (company_id, user_id) DO NOTHING
            """,
            ("id", Guid.CreateVersion7()),
            ("company", company),
            ("user", userId));
        await Sql.ExecAsync(
            app,
            """
            INSERT INTO core.membership_roles (id, company_id, membership_id, role_id)
            SELECT @id, m.company_id, m.id, @role FROM core.memberships m WHERE m.company_id = @company AND m.user_id = @user
            """,
            ("id", Guid.CreateVersion7()),
            ("company", company),
            ("user", userId),
            ("role", role));
    }

    public static Task RemoveRoleAsync(string app, Guid userId, Guid company, Guid role) =>
        Sql.ExecAsync(
            app,
            """
            DELETE FROM core.membership_roles r USING core.memberships m
            WHERE r.membership_id = m.id AND r.company_id = m.company_id AND m.user_id = @user AND m.company_id = @company
              AND r.role_id = @role
            """,
            ("user", userId),
            ("company", company),
            ("role", role));

    public static async Task RemoveMembershipAsync(string app, Guid userId, Guid company)
    {
        await Sql.ExecAsync(
            app,
            """
            DELETE FROM core.membership_roles r USING core.memberships m
            WHERE r.membership_id = m.id AND r.company_id = m.company_id AND m.user_id = @user AND m.company_id = @company
            """,
            ("user", userId),
            ("company", company));
        await Sql.ExecAsync(
            app,
            "DELETE FROM core.memberships WHERE user_id = @user AND company_id = @company",
            ("user", userId),
            ("company", company));
    }

    public static async Task RemoveAllMembershipsAsync(string app, Guid userId)
    {
        await Sql.ExecAsync(
            app,
            """
            DELETE FROM core.membership_roles r USING core.memberships m
            WHERE r.membership_id = m.id AND r.company_id = m.company_id AND m.user_id = @user
            """,
            ("user", userId));
        await Sql.ExecAsync(app, "DELETE FROM core.memberships WHERE user_id = @user", ("user", userId));
    }

    public static Task<string?> SecurityStampAsync(string app, Guid userId) =>
        Sql.ScalarAsync<string>(app, "SELECT security_stamp FROM core.users WHERE id = @id", ("id", userId));

    /// <summary>Audit rows read on the administrator connection (the runtime role has no SELECT on the table).</summary>
    public static async Task<long> AuditCountAsync(string admin, Guid? actorId, Guid? companyId, string outcome, string? objectId = null, string? action = null) =>
        await Sql.ScalarAsync<long>(
            admin,
            """
            SELECT count(*) FROM core.audit_events
            WHERE (@actor::uuid IS NULL OR actor_id = @actor::uuid)
              AND (@company::uuid IS NULL OR company_id = @company::uuid)
              AND outcome = @outcome
              AND (@object::text IS NULL OR lower(object_id) = lower(@object::text))
              AND (@action::text IS NULL OR action = @action::text)
            """,
            ("actor", actorId),
            ("company", companyId),
            ("outcome", outcome),
            ("object", objectId),
            ("action", action));
}
