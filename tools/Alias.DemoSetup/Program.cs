namespace Alias.DemoSetup;

/// <summary>One-shot steps of <c>deploy/compose.demo.yml</c>. Secrets are read from files, never from arguments.</summary>
public static class Program
{
    // Not configurable: the folders are the mount points of the compose file.
    private const string SecretsFolder = "/secrets";

    // The step shares the network of the host's container, where the certificate's name is valid.
    private static readonly Uri HostAddress = new("https://localhost:8443");

    public static async Task<int> Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var secrets = new DemoSecrets(SecretsFolder, TimeProvider.System);
        switch (args)
        {
            case ["prepare", var databaseHost, var database]:
                await Console.Out.WriteLineAsync(secrets.Prepare(databaseHost, database)
                    ? "Demo passwords generated."
                    : "Demo passwords already present; nothing changed.").ConfigureAwait(false);
                return 0;

            case ["seed"]:
                // Set inside this process only, so they do not appear in the container's configuration.
                Environment.SetEnvironmentVariable("ConnectionStrings__AliasApp", await ReadAsync(secrets, DemoSecrets.SeedConnectionFile).ConfigureAwait(false));
                Environment.SetEnvironmentVariable("ALIAS_SEED_PASSWORD", await ReadAsync(secrets, DemoSecrets.DemoPasswordFile).ConfigureAwait(false));
                return await Seed.Program.Main().ConfigureAwait(false);

            case ["sync"] or ["audit"]:
                return await ScenarioAsync(args[0], await ReadAsync(secrets, DemoSecrets.DemoPasswordFile).ConfigureAwait(false)).ConfigureAwait(false);

            case ["show-password"]:
                await Console.Out.WriteLineAsync(await ReadAsync(secrets, DemoSecrets.DemoPasswordFile).ConfigureAwait(false)).ConfigureAwait(false);
                return 0;

            case ["show-certificate"]:
                await Console.Out.WriteLineAsync(await ReadAsync(secrets, DemoSecrets.AppCertificateFile).ConfigureAwait(false)).ConfigureAwait(false);
                return 0;

            default:
                await Console.Error.WriteLineAsync("Usage: prepare <database host> <database> | seed | sync | audit | show-password | show-certificate")
                    .ConfigureAwait(false);
                return 2;
        }
    }

    private static async Task<int> ScenarioAsync(string step, string password)
    {
        using var scenario = new DemoScenario(HostAddress, password);
        try
        {
            await (step == "sync" ? scenario.SyncAsync(Console.Out) : scenario.AuditAsync(Console.Out)).ConfigureAwait(false);
            return 0;
        }
        catch (HttpRequestException ex)
        {
            await Console.Error.WriteLineAsync("The demo did not answer as expected: " + ex.Message).ConfigureAwait(false);
            return 1;
        }
    }

    private static Task<string> ReadAsync(DemoSecrets secrets, string file) => File.ReadAllTextAsync(secrets.PathOf(file));
}
