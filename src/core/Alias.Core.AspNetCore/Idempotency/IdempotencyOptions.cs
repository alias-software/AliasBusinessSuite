namespace Alias.Core.AspNetCore.Idempotency;

/// <summary>Settings of idempotent writes (<c>Alias:Idempotency</c>).</summary>
public sealed class IdempotencyOptions
{
    public const string Section = "Alias:Idempotency";

    /// <summary>
    /// How long a duplicate waits for the request that holds its key before it is answered 409 (<c>lock_timeout</c> of the
    /// claim). At least 1 ms: PostgreSQL reads 0 as "wait forever".
    /// </summary>
    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(2);

    internal bool IsValid() => LockTimeout >= TimeSpan.FromMilliseconds(1) && LockTimeout <= TimeSpan.FromSeconds(30);
}
