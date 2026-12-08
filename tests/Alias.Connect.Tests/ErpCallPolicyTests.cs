using Alias.Connect.Abstractions.Sources;
using Alias.Connect.Runtime;

namespace Alias.Connect.Tests;

/// <summary>Timeout on every call; three attempts with exponential backoff and jitter for transient errors only (ADR-0007).</summary>
public sealed class ErpCallPolicyTests
{
    private readonly List<TimeSpan> _delays = [];

    [Fact(DisplayName = "AT-M1-11 transient error is retried and the call succeeds")]
    public async Task TransientErrorIsRetriedAndTheCallSucceeds()
    {
        var calls = 0;

        var result = await Policy().ExecuteAsync(
            _ => ++calls < 3 ? throw new ErpTransientException("busy") : Task.FromResult(42),
            TestContext.Current.CancellationToken);

        Assert.Equal(42, result);
        Assert.Equal(3, calls);
        Assert.Equal(2, _delays.Count);
    }

    [Fact(DisplayName = "AT-M1-11 persistent transient failure stops after three attempts")]
    public async Task PersistentTransientFailureStopsAfterThreeAttempts()
    {
        var calls = 0;

        var exception = await Assert.ThrowsAsync<ErpCallFailedException>(() => Policy().ExecuteAsync<int>(
            _ =>
            {
                calls++;
                throw new ErpTransientException("unavailable");
            },
            TestContext.Current.CancellationToken));

        Assert.Equal(3, calls);
        Assert.Equal(3, exception.Attempts);
        Assert.True(exception.Transient);
        Assert.IsType<ErpTransientException>(exception.InnerException);
    }

    [Fact(DisplayName = "AT-M1-11 non transient error is not retried")]
    public async Task NonTransientErrorIsNotRetried()
    {
        var calls = 0;

        var exception = await Assert.ThrowsAsync<ErpCallFailedException>(() => Policy().ExecuteAsync<int>(
            _ =>
            {
                calls++;
                throw new UnauthorizedAccessException("denied");
            },
            TestContext.Current.CancellationToken));

        Assert.Equal(1, calls);
        Assert.False(exception.Transient);
        Assert.Empty(_delays);
    }

    [Fact(DisplayName = "AT-M1-11 call timeout is enforced even when the adapter ignores cancellation")]
    public async Task CallTimeoutIsEnforcedEvenWhenTheAdapterIgnoresCancellation()
    {
        var calls = 0;
        var never = new TaskCompletionSource<int>();

        var exception = await Assert.ThrowsAsync<ErpCallFailedException>(() => Policy(timeout: TimeSpan.FromMilliseconds(50)).ExecuteAsync(
            _ =>
            {
                calls++;
                return never.Task;
            },
            TestContext.Current.CancellationToken));

        Assert.Equal(3, calls);
        Assert.IsType<TimeoutException>(exception.InnerException);
    }

    [Fact(DisplayName = "AT-M1-11 cooperative timeout is retried as transient")]
    public async Task CooperativeTimeoutIsRetriedAsTransient()
    {
        var calls = 0;

        var result = await Policy(timeout: TimeSpan.FromMilliseconds(50)).ExecuteAsync(
            async token =>
            {
                if (++calls == 1)
                {
                    await Task.Delay(Timeout.Infinite, token);
                }

                return 7;
            },
            TestContext.Current.CancellationToken);

        Assert.Equal(7, result);
        Assert.Equal(2, calls);
    }

    [Fact(DisplayName = "AT-M1-11 caller cancellation is not retried")]
    public async Task CallerCancellationIsNotRetried()
    {
        var calls = 0;
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Policy().ExecuteAsync<int>(
            _ =>
            {
                calls++;
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            },
            cts.Token));

        Assert.Equal(1, calls);
    }

    [Fact(DisplayName = "AT-M1-11 backoff is exponential with bounded jitter")]
    public void BackoffIsExponentialWithBoundedJitter()
    {
        var options = new ConnectRuntimeOptions { BaseBackoff = TimeSpan.FromMilliseconds(100), MaxBackoff = TimeSpan.FromSeconds(1) };

        Assert.Equal(TimeSpan.FromMilliseconds(100), ErpCallPolicy.Backoff(options, attempt: 1, jitter: 0));
        Assert.Equal(TimeSpan.FromMilliseconds(200), ErpCallPolicy.Backoff(options, attempt: 2, jitter: 0));
        Assert.Equal(TimeSpan.FromMilliseconds(300), ErpCallPolicy.Backoff(options, attempt: 2, jitter: 0.5));
        Assert.Equal(TimeSpan.FromSeconds(1), ErpCallPolicy.Backoff(options, attempt: 10, jitter: 0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => ErpCallPolicy.Backoff(options, attempt: 1, jitter: 0.6));
    }

    [Fact(DisplayName = "AT-M1-11 runtime options reject unbounded retries and a lease shorter than a call")]
    public void RuntimeOptionsRejectUnboundedRetriesAndALeaseShorterThanACall()
    {
        new ConnectRuntimeOptions().Validate();
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxAttempts = 0 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxAttempts = 6 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { CallTimeout = TimeSpan.Zero }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { PageSize = 0 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions
        {
            CallTimeout = TimeSpan.FromMinutes(1),
            LeaseDuration = TimeSpan.FromMinutes(2),
        }.Validate());
    }

    [Fact(DisplayName = "AT-M1-19 runtime options reject unbounded run, record and dead letter limits")]
    public void RuntimeOptionsRejectUnboundedRunRecordAndDeadLetterLimits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { FutureChangeTolerance = TimeSpan.FromSeconds(-1) }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { FutureChangeTolerance = TimeSpan.FromHours(2) }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { PageSize = 100, MaxRecordsPerRun = 99 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxRecordsPerRun = 1_000_001 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxRunDuration = TimeSpan.Zero }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxRunDuration = TimeSpan.FromHours(25) }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxFieldsPerRecord = 0 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxFieldsPerRecord = 10_001 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxDeadLetterPayloadLength = 4095 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectRuntimeOptions { MaxDeadLetterPayloadLength = 1_048_577 }.Validate());
        new ConnectRuntimeOptions { FutureChangeTolerance = TimeSpan.Zero, PageSize = 1, MaxRecordsPerRun = 1, MaxDeadLetterPayloadLength = 4096 }.Validate();
    }

    private ErpCallPolicy Policy(TimeSpan? timeout = null) =>
        new(
            new ConnectRuntimeOptions { CallTimeout = timeout ?? TimeSpan.FromSeconds(5), BaseBackoff = TimeSpan.FromMilliseconds(10) },
            TimeProvider.System,
            (delay, _) =>
            {
                _delays.Add(delay);
                return Task.CompletedTask;
            });
}
