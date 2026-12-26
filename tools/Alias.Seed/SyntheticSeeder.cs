using System.Security.Cryptography;
using Alias.Connect.Abstractions;
using Alias.Connect.Runtime;
using Alias.Connect.Runtime.Persistence;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Core.Companies;
using Alias.Core.Identity;
using Alias.Crm;
using Alias.Crm.Accounts;
using Alias.Crm.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alias.Seed;

/// <summary>A seeded synthetic user and, when generated, its one-time password.</summary>
public sealed record SeededUser(string UserName, string Roles, string? GeneratedPassword);

/// <summary>Outcome of <see cref="SyntheticSeeder.SeedAsync"/>.</summary>
public sealed record SeedResult(bool AlreadySeeded, IReadOnlyList<SeededUser> Users);

/// <summary>
/// Seeds <b>synthetic, fictitious</b> demo data (M1 §8, T02): the tenant "ALIAS Démo (synthétique)" — tenant identity is
/// deployment configuration (ADR-0004), so no tenant row — companies "Atlas Démo SARL" and "Oasis Démo SA", the M1
/// role→permission catalogue, users per role plus one user in both companies, a mock ERP connection per company, 42 accounts
/// in Atlas (more than one page) and 2 in Oasis. Never part of production migrations. Runs as <c>alias_app</c>, only on databases named
/// <c>alias_dev_*</c>, <c>alias_demo_*</c>, <c>alias_test</c> or <c>alias_test_*</c>, in one transaction, and does nothing if already seeded.
/// </summary>
public static class SyntheticSeeder
{
    public const string TenantName = "ALIAS Démo (synthétique)";

    public const string EmailDomain = "demo.alias.example";

    public static readonly Guid AtlasCompanyId = Guid.Parse("019ad000-0000-7000-8000-00000000a71a");

    public static readonly Guid OasisCompanyId = Guid.Parse("019ad000-0000-7000-8000-00000000045a");

    /// <summary>
    /// Mock ERP connection of Atlas. Fixed, like the company ids, so that a setup can name its credential variable
    /// (<see cref="CredentialBinding"/>) without reading the database. An id is not a secret.
    /// </summary>
    public static readonly Guid AtlasConnectionId = Guid.Parse("019ad000-0000-7000-8000-00000000c71a");

    /// <summary>Mock ERP connection of Oasis; fixed like <see cref="AtlasConnectionId"/>.</summary>
    public static readonly Guid OasisConnectionId = Guid.Parse("019ad000-0000-7000-8000-00000000c45a");

    private static readonly string[] AllowedDatabasePrefixes = { "alias_dev_", "alias_demo_", "alias_test_" };

    /// <summary>Identity password policy for M1 (ADR-0005: minimum 12; Identity defaults: upper, lower, digit, symbol).</summary>
    public const int MinimumPasswordLength = 12;

    /// <summary>M1 role catalogue (ADR-0005). <c>core.audit.read</c> is a separate permission held by TenantAdmin.</summary>
    public static IReadOnlyDictionary<string, string[]> RoleCatalogue { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["TenantAdmin"] = new[]
        {
            CrmPermissions.AccountsRead, CrmPermissions.AccountsCreate, ConnectPermissions.SyncRun,
            CorePermissions.AuditRead, CorePermissions.UsersManage,
        },
        ["SalesManager"] = new[] { CrmPermissions.AccountsRead, CrmPermissions.AccountsCreate, ConnectPermissions.SyncRun },
        ["SalesRep"] = new[] { CrmPermissions.AccountsRead, CrmPermissions.AccountsCreate },
        ["ReadOnly"] = new[] { CrmPermissions.AccountsRead },
    };

    // user name, display name, (company, role) grants. Explicit arrays (not collection expressions): the pinned
    // Semgrep C# parser cannot fully parse nested collection expressions and the SAST gate runs with --strict.
    private static readonly (string UserName, string DisplayName, (Guid Company, string Role)[] Grants)[] Users =
    {
        ("tenant.admin", "Admin Démo (synthétique)", new[] { (AtlasCompanyId, "TenantAdmin"), (OasisCompanyId, "TenantAdmin") }),
        ("sales.manager", "Responsable Ventes Démo (synthétique)", new[] { (AtlasCompanyId, "SalesManager") }),
        ("sales.rep", "Commercial Démo (synthétique)", new[] { (AtlasCompanyId, "SalesRep") }),
        ("read.only", "Lecteur Démo (synthétique)", new[] { (AtlasCompanyId, "ReadOnly") }),
        ("oasis.rep", "Commercial Oasis Démo (synthétique)", new[] { (OasisCompanyId, "SalesRep") }),
        ("multi.company", "Multi-sociétés Démo (synthétique)", new[] { (AtlasCompanyId, "SalesRep"), (OasisCompanyId, "SalesManager") }),
    };

    /// <param name="appConnectionString">Connection as <c>alias_app</c> to a dev/demo/test database.</param>
    /// <param name="sharedPassword">Password for every synthetic user (e.g. from <c>ALIAS_SEED_PASSWORD</c>); null generates one per user.</param>
    public static async Task<SeedResult> SeedAsync(string appConnectionString, string? sharedPassword, CancellationToken cancellationToken)
    {
        if (sharedPassword is not null)
        {
            EnsurePasswordPolicy(sharedPassword);
        }

        await using var connection = new NpgsqlConnection(appConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureSafeTargetAsync(connection, cancellationToken).ConfigureAwait(false);

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var core = new CoreDbContext(new DbContextOptionsBuilder<CoreDbContext>().UseNpgsql(connection).Options);
        await core.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);

        if (await core.Companies.AnyAsync(c => c.Id == AtlasCompanyId || c.Id == OasisCompanyId, cancellationToken).ConfigureAwait(false))
        {
            return new SeedResult(true, Array.Empty<SeededUser>());
        }

        var now = DateTimeOffset.UtcNow;
        core.Companies.AddRange(
            new Company { Id = AtlasCompanyId, Name = "Atlas Démo SARL", CreatedAt = now },
            new Company { Id = OasisCompanyId, Name = "Oasis Démo SA", CreatedAt = now });

        var roles = RoleCatalogue.Keys.ToDictionary(name => name, name => new Role { Name = name, CreatedAt = now }, StringComparer.Ordinal);
        core.Roles.AddRange(roles.Values);
        core.RolePermissions.AddRange(RoleCatalogue.SelectMany(entry =>
            entry.Value.Select(permission => new RolePermissionGrant { RoleId = roles[entry.Key].Id, Permission = permission })));

        var hasher = new PasswordHasher<AliasUser>();
        var normalizer = new UpperInvariantLookupNormalizer();
        var seeded = new List<SeededUser>();
        Guid adminId = default;
        foreach (var (userName, displayName, grants) in Users)
        {
            var email = $"{userName}@{EmailDomain}";
            var user = new AliasUser
            {
                DisplayName = displayName,
                UserName = email,
                NormalizedUserName = normalizer.NormalizeName(email),
                Email = email,
                NormalizedEmail = normalizer.NormalizeEmail(email),
                EmailConfirmed = true,
                LockoutEnabled = true,
                CreatedAt = now,
            };
            var generated = sharedPassword is null ? GeneratePassword() : null;
            user.PasswordHash = hasher.HashPassword(user, sharedPassword ?? generated!);
            core.Users.Add(user);
            if (userName == "tenant.admin")
            {
                adminId = user.Id;
            }

            foreach (var (companyId, roleName) in grants)
            {
                var membership = core.Memberships.Local.FirstOrDefault(m => m.UserId == user.Id && m.CompanyId == companyId)
                    ?? core.Memberships.Add(new Membership { CompanyId = companyId, UserId = user.Id, CreatedAt = now }).Entity;
                core.MembershipRoles.Add(new MembershipRole { CompanyId = companyId, MembershipId = membership.Id, RoleId = roles[roleName].Id });
            }

            seeded.Add(new SeededUser(email, string.Join(", ", grants.Select(g => $"{CompanyLabel(g.Company)}:{g.Role}")), generated));
        }

        await core.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await using (var connect = new ConnectDbContext(new DbContextOptionsBuilder<ConnectDbContext>().UseNpgsql(connection).Options))
        {
            await connect.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
            foreach (var (companyId, connectionId) in new[] { (AtlasCompanyId, AtlasConnectionId), (OasisCompanyId, OasisConnectionId) })
            {
                connect.Connections.Add(new Connection
                {
                    Id = connectionId,
                    CompanyId = companyId,
                    AdapterType = "mock",
                    AdapterProfile = "mock-v1",
                    DisplayName = "ERP fictif (mock, synthétique)",
                    Settings = """{"fixture":"synthetic-customers-v1"}""",
                    SecretReference = CredentialBinding.EnvironmentReference(connectionId),
                    IsEnabled = true,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            }

            await connect.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(connection).Options))
        {
            await crm.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
            crm.Accounts.AddRange(
                Account(AtlasCompanyId, "Sahara Négoce (démo)", "ATL-001", "000000000000001", "Casablanca", adminId, now),
                Account(AtlasCompanyId, "Rif Distribution (démo)", "ATL-002", null, "Tanger", adminId, now),
                Account(AtlasCompanyId, "Souss Agro (démo)", null, "000000000000003", "Agadir", adminId, now),
                Account(OasisCompanyId, "Draa Services (démo)", "OAS-001", "000000000000004", "Ouarzazate", adminId, now),
                Account(OasisCompanyId, "Atlas Pièces (démo)", "ATL-001", null, "Marrakech", adminId, now));
            crm.Accounts.AddRange(DemoAccounts.Atlas.Select(a =>
                Account(AtlasCompanyId, a.Name, a.Code, a.Ice, a.City, adminId, now, a.Phone)));
            await crm.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new SeedResult(false, seeded);

        static string CompanyLabel(Guid company) => company == AtlasCompanyId ? "Atlas" : "Oasis";
    }

    /// <summary>Generated password: 20 random characters plus one of each class (Identity default rules), shown once.</summary>
    public static string GeneratePassword()
    {
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var chars = new char[20];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars) + "Aa7!";
    }

    private static Account Account(Guid companyId, string name, string? code, string? ice, string city, Guid createdBy, DateTimeOffset now, string? phone = null) =>
        new()
        {
            CompanyId = companyId,
            Name = name,
            Code = code,
            Ice = ice,
            City = city,
            Email = $"contact.{code?.ToLowerInvariant() ?? "sans-code"}@{EmailDomain}",
            Phone = phone,
            Source = AccountSource.Manual,
            CreatedAt = now,
            CreatedBy = createdBy,
            UpdatedAt = now,
            UpdatedBy = createdBy,
        };

    /// <summary>True only for <c>alias_test</c> and databases named <c>alias_dev_*</c>, <c>alias_demo_*</c> or <c>alias_test_*</c>.</summary>
    public static bool IsAllowedDatabase(string database) =>
        string.Equals(database, "alias_test", StringComparison.Ordinal)
        || AllowedDatabasePrefixes.Any(prefix => database.StartsWith(prefix, StringComparison.Ordinal) && database.Length > prefix.Length);

    /// <summary>
    /// Rejects a shared seed password that the product login policy would reject (the value is never echoed). Character
    /// classes are ASCII, exactly as ASP.NET Core Identity's <c>PasswordValidator</c> defines them: upper <c>A-Z</c>,
    /// lower <c>a-z</c>, digit <c>0-9</c>, and any other character counts as non-alphanumeric. So "É" or "١" (Arabic-Indic
    /// one) never satisfy the upper-case or digit rule (review round 2, N-5).
    /// </summary>
    public static void EnsurePasswordPolicy(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var valid = password.Length >= MinimumPasswordLength
            && password.Any(char.IsAsciiLetterUpper)
            && password.Any(char.IsAsciiLetterLower)
            && password.Any(char.IsAsciiDigit)
            && password.Any(c => !char.IsAsciiLetterOrDigit(c));
        if (!valid)
        {
            throw new ArgumentException(
                $"ALIAS_SEED_PASSWORD must have at least {MinimumPasswordLength} characters with an upper-case letter, a lower-case letter, a digit and a symbol.",
                nameof(password));
        }
    }

    private static async Task EnsureSafeTargetAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT current_database(), current_user", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        var database = reader.GetString(0);
        var user = reader.GetString(1);
        if (!IsAllowedDatabase(database))
        {
            throw new InvalidOperationException(
                $"Refusing to seed database '{database}': synthetic data only goes into alias_dev_*, alias_demo_*, alias_test or alias_test_* databases.");
        }

        if (!string.Equals(user, DatabaseRoles.App, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The seeder runs as '{DatabaseRoles.App}' (connected as '{user}').");
        }
    }
}
