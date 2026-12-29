using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Alias.DemoSetup;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Demo;

/// <summary>The generated secrets of the local demo (T09a step 2). No database and no container.</summary>
public sealed class DemoSecretsTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("alias-demo-secrets-");
    private readonly Clock _clock = new();
    private readonly DemoSecrets _secrets;

    public DemoSecretsTests() => _secrets = new DemoSecrets(_folder.FullName, _clock);

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact(DisplayName = "Each step gets only its own database account")]
    public void EachStepGetsOnlyItsOwnDatabaseAccount()
    {
        Assert.True(_secrets.Prepare("db", "alias_demo_crm"));

        var admin = new NpgsqlConnectionStringBuilder(Setting(DemoSecrets.ProvisionSettingsFile, "ConnectionStrings:AliasAdmin"));
        var migrator = new NpgsqlConnectionStringBuilder(Setting(DemoSecrets.MigrateSettingsFile, "ConnectionStrings:AliasMigrator"));
        var app = new NpgsqlConnectionStringBuilder(Setting(DemoSecrets.AppSettingsFile, "ConnectionStrings:AliasApp"));

        Assert.Equal(["postgres", "alias_migrator", "alias_app"], new[] { admin.Username, migrator.Username, app.Username });
        Assert.All(new[] { admin, migrator, app }, static connection => Assert.Equal("alias_demo_crm", connection.Database));
        Assert.Equal(admin.Password, Read(DemoSecrets.SuperuserPasswordFile));
        Assert.Equal(migrator.Password, Setting(DemoSecrets.ProvisionSettingsFile, "AliasDatabase:MigratorPassword"));
        Assert.Equal(app.Password, Setting(DemoSecrets.ProvisionSettingsFile, "AliasDatabase:AppPassword"));
        Assert.Equal(app.ConnectionString, Read(DemoSecrets.SeedConnectionFile));

        Assert.Single(Settings(DemoSecrets.MigrateSettingsFile));
        Assert.Single(Settings(DemoSecrets.AppSettingsFile));
        string[] passwords =
        [
            admin.Password!, migrator.Password!, app.Password!,
            Setting(DemoSecrets.ProvisionSettingsFile, "AliasDatabase:AuditReaderPassword"), Read(DemoSecrets.DemoPasswordFile)
        ];
        Assert.Equal(passwords.Length, passwords.Distinct(StringComparer.Ordinal).Count());
        Assert.All(passwords, static password => Assert.True(password.Length >= 20));
    }

    [Fact(DisplayName = "A second start changes nothing")]
    public void ASecondStartChangesNothing()
    {
        Assert.True(_secrets.Prepare("db", "alias_demo_crm"));
        var before = Snapshot();

        Assert.False(_secrets.Prepare("db", "alias_demo_crm"));

        Assert.Equal(before, Snapshot());
    }

    [Fact(DisplayName = "An interrupted first start is repeated")]
    public void AnInterruptedFirstStartIsRepeated()
    {
        _secrets.Prepare("db", "alias_demo_crm");
        File.Delete(_secrets.PathOf("complete"));

        Assert.True(_secrets.Prepare("db", "alias_demo_crm"));

        var app = new NpgsqlConnectionStringBuilder(Setting(DemoSecrets.AppSettingsFile, "ConnectionStrings:AliasApp"));
        Assert.Equal(app.Password, Setting(DemoSecrets.ProvisionSettingsFile, "AliasDatabase:AppPassword"));
    }

    [Fact(DisplayName = "A first start interrupted between two files is repeated")]
    public void APartialFolderIsRepeated()
    {
        _secrets.Prepare("db", "alias_demo_crm");
        File.Delete(_secrets.PathOf("complete"));
        File.Delete(_secrets.PathOf(DemoSecrets.AppSettingsFile));
        File.Move(_secrets.PathOf(DemoSecrets.MigrateSettingsFile), _secrets.PathOf(DemoSecrets.MigrateSettingsFile + ".new"));

        Assert.True(_secrets.Prepare("db", "alias_demo_crm"));

        Assert.DoesNotContain(_folder.EnumerateFiles("*", SearchOption.AllDirectories), static file => file.Extension == ".new");
        var app = new NpgsqlConnectionStringBuilder(Setting(DemoSecrets.AppSettingsFile, "ConnectionStrings:AliasApp"));
        var migrator = new NpgsqlConnectionStringBuilder(Setting(DemoSecrets.MigrateSettingsFile, "ConnectionStrings:AliasMigrator"));
        Assert.Equal(app.Password, Setting(DemoSecrets.ProvisionSettingsFile, "AliasDatabase:AppPassword"));
        Assert.Equal(migrator.Password, Setting(DemoSecrets.ProvisionSettingsFile, "AliasDatabase:MigratorPassword"));
    }

    [Fact(DisplayName = "A certificate that does not belong to its key is replaced and the passwords stay")]
    public void AMismatchedCertificateIsReplaced()
    {
        _secrets.Prepare("db", "alias_demo_crm");
        var password = Read(DemoSecrets.DemoPasswordFile);
        var oldCertificate = Read(DemoSecrets.AppCertificateFile);
        using (var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            File.Delete(_secrets.PathOf(DemoSecrets.AppCertificateKeyFile));
            File.WriteAllText(_secrets.PathOf(DemoSecrets.AppCertificateKeyFile), otherKey.ExportPkcs8PrivateKeyPem());
        }

        Assert.False(_secrets.Prepare("db", "alias_demo_crm"));

        using var certificate = Certificate();
        Assert.True(certificate.HasPrivateKey);
        Assert.NotEqual(oldCertificate, Read(DemoSecrets.AppCertificateFile));
        Assert.Equal(password, Read(DemoSecrets.DemoPasswordFile));
    }

    [Fact(DisplayName = "The certificate is for localhost only and cannot sign others")]
    public void TheCertificateIsForLocalhostOnlyAndCannotSignOthers()
    {
        _secrets.Prepare("db", "alias_demo_crm");
        using var certificate = Certificate();

        Assert.True(certificate.MatchesHostname("localhost", allowWildcards: false, allowCommonName: false));
        var names = Assert.Single(certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>());
        Assert.Equal(["localhost"], names.EnumerateDnsNames());
        Assert.Empty(names.EnumerateIPAddresses());
        Assert.False(Assert.Single(certificate.Extensions.OfType<X509BasicConstraintsExtension>()).CertificateAuthority);
        Assert.Equal(
            X509KeyUsageFlags.DigitalSignature,
            Assert.Single(certificate.Extensions.OfType<X509KeyUsageExtension>()).KeyUsages);
        Assert.DoesNotContain("PRIVATE", Read(DemoSecrets.AppCertificateFile), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "The certificate is renewed before it expires and the passwords stay")]
    public void TheCertificateIsRenewedBeforeItExpiresAndThePasswordsStay()
    {
        _secrets.Prepare("db", "alias_demo_crm");
        using var first = Certificate();
        var password = Read(DemoSecrets.DemoPasswordFile);

        _clock.Now = _clock.Now.AddDays(334);
        Assert.False(_secrets.Prepare("db", "alias_demo_crm"));
        using (var kept = Certificate())
        {
            Assert.Equal(first.Thumbprint, kept.Thumbprint);
        }

        _clock.Now = _clock.Now.AddDays(2);
        Assert.False(_secrets.Prepare("db", "alias_demo_crm"));
        using var renewed = Certificate();
        Assert.NotEqual(first.Thumbprint, renewed.Thumbprint);
        Assert.Equal(password, Read(DemoSecrets.DemoPasswordFile));
    }

    [Fact(DisplayName = "Only the owner reads the files and the database account reads one")]
    public void OnlyTheOwnerReadsTheFilesAndTheDatabaseAccountReadsOne()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix file modes; the demo's secrets are always on a Linux volume.");
            return;
        }

        _secrets.Prepare("db", "alias_demo_crm");
        foreach (var file in _folder.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            var expected = file.FullName == _secrets.PathOf(DemoSecrets.SuperuserPasswordFile)
                ? UnixFileMode.UserRead | UnixFileMode.GroupRead
                : UnixFileMode.UserRead;
            Assert.Equal(expected, file.UnixFileMode);
        }
    }

    private X509Certificate2 Certificate() =>
        X509Certificate2.CreateFromPemFile(_secrets.PathOf(DemoSecrets.AppCertificateFile), _secrets.PathOf(DemoSecrets.AppCertificateKeyFile));

    private string Read(string file) => File.ReadAllText(_secrets.PathOf(file));

    private Dictionary<string, string> Settings(string file) => JsonSerializer.Deserialize<Dictionary<string, string>>(Read(file))!;

    private string Setting(string file, string name) => Settings(file)[name];

    private Dictionary<string, string> Snapshot() =>
        _folder.EnumerateFiles("*", SearchOption.AllDirectories).ToDictionary(static file => file.FullName, static file => File.ReadAllText(file.FullName));

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
