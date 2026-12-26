using Alias.Core.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Alias.Crm.Host.Connect;

/// <summary>Settings of sync runs started over HTTP (<c>Connect:SyncRuns</c>).</summary>
public sealed class SyncRunHostOptions
{
    public const string Section = "Connect:SyncRuns";

    /// <summary>
    /// Longest run started over HTTP, which is also how long its request keeps a database transaction open. When it is
    /// reached, the run ends <c>interrupted</c> and the next run continues from the watermark.
    /// </summary>
    public TimeSpan MaxDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Starts in progress in this host, all companies together. Each one can use two pooled connections.</summary>
    public int MaxConcurrent { get; set; } = 10;

    /// <summary>Starts in progress of one company; below <see cref="MaxConcurrent"/>, so that no company takes every slot.</summary>
    public int MaxConcurrentPerCompany { get; set; } = 5;
}

/// <summary>Refuses the start of the host with limits that would let sync runs exhaust the connection pool.</summary>
internal sealed class SyncRunHostOptionsValidator : IValidateOptions<SyncRunHostOptions>
{
    /// <summary>Pooled connections kept for everything that is not a sync start.</summary>
    public const int ReservedConnections = 10;

    private const int ConnectionsPerRun = 2;

    private readonly AliasDatabaseConnection _database;

    public SyncRunHostOptionsValidator(AliasDatabaseConnection database)
    {
        _database = database;
    }

    public ValidateOptionsResult Validate(string? name, SyncRunHostOptions options)
    {
        const string Section = SyncRunHostOptions.Section;
        if (options.MaxDuration < TimeSpan.FromSeconds(1) || options.MaxDuration > TimeSpan.FromHours(1))
        {
            return ValidateOptionsResult.Fail(Section + ":MaxDuration must be between 1 s and 1 h.");
        }

        if (options.MaxConcurrentPerCompany < 1 || options.MaxConcurrentPerCompany >= options.MaxConcurrent)
        {
            return ValidateOptionsResult.Fail(Section + ":MaxConcurrentPerCompany must be at least 1 and less than " + Section + ":MaxConcurrent.");
        }

        var needed = ((long)ConnectionsPerRun * options.MaxConcurrent) + ReservedConnections;
        if (PoolSize() is { } available && needed > available)
        {
            // Numbers only: the connection string may contain a password.
            return ValidateOptionsResult.Fail(
                $"{Section}:MaxConcurrent = {options.MaxConcurrent} needs a Maximum Pool Size of at least {needed} in {_database} "
                + $"({ConnectionsPerRun} connections per sync run and {ReservedConnections} for other requests), but it is {available}. "
                + "Raise the pool size or lower the limit.");
        }

        return ValidateOptionsResult.Success;
    }

    /// <summary>Null without pooling, or when the connection string is missing or invalid: the database startup check reports that.</summary>
    private int? PoolSize()
    {
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(_database.ConnectionString);
            return connection.Pooling && _database.ConnectionString.Length > 0 ? connection.MaxPoolSize : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
