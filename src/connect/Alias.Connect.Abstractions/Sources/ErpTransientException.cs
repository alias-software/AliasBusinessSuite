namespace Alias.Connect.Abstractions.Sources;

/// <summary>
/// Thrown by an adapter for a failure that may succeed when retried (unavailable ERP, network reset, throttling).
/// Only these and call timeouts are retried by the runtime (ADR-0007: bounded retries for transient errors only); any
/// other exception fails the run at once. Messages may be logged after redaction, so adapters should still never put a
/// credential in them.
/// </summary>
public sealed class ErpTransientException : Exception
{
    public ErpTransientException()
    {
    }

    public ErpTransientException(string message)
        : base(message)
    {
    }

    public ErpTransientException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
