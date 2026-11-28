namespace Alias.Seed;

/// <summary>
/// <c>dotnet run --project tools/Alias.Seed</c> with <c>ConnectionStrings__AliasApp</c> (alias_app connection to an
/// <c>alias_dev_*</c> / <c>alias_demo_*</c> database) and optionally <c>ALIAS_SEED_PASSWORD</c> (one password for all
/// synthetic users; otherwise a password per user is generated and printed once, never stored).
/// </summary>
public static class Program
{
    public static async Task<int> Main()
    {
        await Console.Error.WriteLineAsync(
            "WARNING: Alias.Seed writes SYNTHETIC demo data. Run it only on a local alias_dev_*/alias_demo_* database; never in CI and "
            + "never against shared or production databases. Generated passwords are printed once to this console.").ConfigureAwait(false);
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__AliasApp");
        if (string.IsNullOrEmpty(connectionString))
        {
            await Console.Error.WriteLineAsync("Set ConnectionStrings__AliasApp (alias_app connection to an alias_dev_* or alias_demo_* database).")
                .ConfigureAwait(false);
            return 2;
        }

        var sharedPassword = Environment.GetEnvironmentVariable("ALIAS_SEED_PASSWORD");
        var result = await SyntheticSeeder.SeedAsync(
            connectionString,
            string.IsNullOrEmpty(sharedPassword) ? null : sharedPassword,
            CancellationToken.None).ConfigureAwait(false);

        if (result.AlreadySeeded)
        {
            Console.WriteLine("Synthetic data already present; nothing changed.");
            return 0;
        }

        Console.WriteLine($"Seeded SYNTHETIC tenant '{SyntheticSeeder.TenantName}': Atlas Démo SARL, Oasis Démo SA (fictitious data).");
        foreach (var user in result.Users)
        {
            Console.WriteLine(user.GeneratedPassword is null
                ? $"  {user.UserName}  [{user.Roles}]  password: ALIAS_SEED_PASSWORD"
                : $"  {user.UserName}  [{user.Roles}]  password (shown once): {user.GeneratedPassword}");
        }

        return 0;
    }
}
