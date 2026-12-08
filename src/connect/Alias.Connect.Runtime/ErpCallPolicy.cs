using Alias.Connect.Abstractions.Sources;

namespace Alias.Connect.Runtime;

/// <summary>
/// Timeout on every adapter call and bounded retries for transient errors only (ADR-0007): a call that does not finish
/// within <see cref="ConnectRuntimeOptions.CallTimeout"/> is cancelled and abandoned (enforced with <c>WaitAsync</c>, so
/// it also holds for an adapter that ignores cancellation); timeouts and <see cref="ErpTransientException"/> are retried
/// up to <see cref="ConnectRuntimeOptions.MaxAttempts"/> attempts with exponential backoff plus jitter; anything else
/// fails at once. Cancellation by the caller is never retried.
/// </summary>
internal sealed class ErpCallPolicy
{
    private readonly ConnectRuntimeOptions _options;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public ErpCallPolicy(ConnectRuntimeOptions options, TimeProvider time, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _options = options;
        _time = time;
        _delay = delay ?? ((wait, token) => Task.Delay(wait, time, token));
    }

    /// <summary>Called before each retry with the failed attempt number, the delay and the failure.</summary>
    public Action<int, TimeSpan, Exception>? OnRetry { get; init; }

    /// <summary>Exponential backoff <c>base × 2^(attempt−1) × (1 + jitter)</c>, capped; <paramref name="jitter"/> in [0, 0.5].</summary>
    public static TimeSpan Backoff(ConnectRuntimeOptions options, int attempt, double jitter)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(jitter, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(jitter, 0.5);
        var exponential = options.BaseBackoff.TotalMilliseconds * Math.Pow(2, Math.Min(attempt - 1, 20)) * (1 + jitter);
        return TimeSpan.FromMilliseconds(Math.Min(exponential, options.MaxBackoff.TotalMilliseconds));
    }

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);
        for (var attempt = 1; ; attempt++)
        {
            Exception failure;
            using (var timeoutCts = new CancellationTokenSource(_options.CallTimeout, _time))
            using (var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token))
            {
                try
                {
                    return await call(attemptCts.Token).WaitAsync(_options.CallTimeout, _time, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException exception)
                {
                    failure = new TimeoutException($"ERP call timed out after {_options.CallTimeout.TotalSeconds:0.###} s.", exception);
                }
                catch (TimeoutException exception)
                {
                    failure = exception;
                }
                catch (ErpTransientException exception)
                {
                    failure = exception;
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    throw new ErpCallFailedException(attempt, transient: false, exception);
                }
            }

            if (attempt >= _options.MaxAttempts)
            {
                throw new ErpCallFailedException(attempt, transient: true, failure);
            }

            var wait = Backoff(_options, attempt, Random.Shared.NextDouble() * 0.5);
            OnRetry?.Invoke(attempt, wait, failure);
            await _delay(wait, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>An adapter call failed for good: non-transient error, or transient error after the last attempt.</summary>
public sealed class ErpCallFailedException : Exception
{
    public ErpCallFailedException()
    {
    }

    public ErpCallFailedException(string message)
        : base(message)
    {
    }

    public ErpCallFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ErpCallFailedException(int attempts, bool transient, Exception innerException)
        : base(
            transient
                ? $"ERP call failed after {attempts} attempt(s) (transient error)."
                : $"ERP call failed on attempt {attempts} (non-transient error, not retried).",
            innerException)
    {
        Attempts = attempts;
        Transient = transient;
    }

    public int Attempts { get; }

    public bool Transient { get; }
}
