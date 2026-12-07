namespace Alias.Core.AspNetCore.Hosting;

/// <summary>
/// The product host's runtime database connection (role <c>alias_app</c>, ADR-0006), from
/// <c>ConnectionStrings:AliasApp</c> (environment variable <c>ConnectionStrings__AliasApp</c> or user-secrets, never a
/// committed file). Read when first resolved, so host settings applied after <c>Program</c> (tests) are honoured.
/// </summary>
public sealed class AliasDatabaseConnection
{
    /// <summary>Connection string name (same as the seeder's).</summary>
    public const string Name = "AliasApp";

    public AliasDatabaseConnection(string? connectionString)
    {
        ConnectionString = connectionString ?? string.Empty;
    }

    /// <summary>Empty when not configured (the startup safety check then refuses to start).</summary>
    public string ConnectionString { get; }

    /// <summary>Not part of any message or log: the value may contain a password.</summary>
    public override string ToString() => $"ConnectionStrings:{Name}";
}
