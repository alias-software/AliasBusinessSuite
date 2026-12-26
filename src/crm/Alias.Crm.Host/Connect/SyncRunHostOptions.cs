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

    internal bool IsValid() => MaxDuration >= TimeSpan.FromSeconds(1) && MaxDuration <= TimeSpan.FromHours(1);
}
