using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Alias.Core.AspNetCore.Audit;

/// <summary>What flood control decided for one denial row.</summary>
internal enum DenialDecision
{
    /// <summary>Write the denial row.</summary>
    Write,

    /// <summary>First suppressed denial of the key's window: write one <c>core.audit.denials_throttled</c> row instead.</summary>
    WriteThrottled,

    /// <summary>Suppressed: write nothing.</summary>
    Suppress,
}

/// <summary>Flood-control key: action, actor (user id, or the truncated client IP for anonymous actors) and company.</summary>
internal readonly record struct DenialKey(string Action, string Actor, Guid? CompanyId);

/// <summary>
/// Denial-audit flood control (T03 security S-05, T04 brief item 5): one <see cref="FixedWindowRateLimiter"/>
/// (System.Threading.RateLimiting) per <see cref="DenialKey"/>, at most <see cref="DenialFloodControlOptions.PermitLimit"/>
/// denial rows per key per <see cref="DenialFloodControlOptions.Window"/>; a key's first window starts at its first denial.
/// The first suppressed denial of a window yields <see cref="DenialDecision.WriteThrottled"/>, later ones
/// <see cref="DenialDecision.Suppress"/>. At most <see cref="DenialFloodControlOptions.MaxPartitions"/> keys are kept;
/// keys idle for a whole window are evicted (their window is over), and when the bound is still reached further keys share
/// one limiter per action with the same limit and window, so memory stays bounded. Single-host state (singleton), not
/// shared between processes. Success rows never pass through here.
/// </summary>
internal sealed class DenialFloodControl : IDisposable
{
    private readonly DenialFloodControlOptions _options;

    private readonly ConcurrentDictionary<DenialKey, Partition> _partitions = new();

    private readonly ConcurrentDictionary<string, Partition> _overflow = new(StringComparer.Ordinal);

    private readonly object _evictionLock = new();

    private long _lastEvictionTimestamp;

    public DenialFloodControl(IOptions<DenialFloodControlOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
    }

    /// <summary>Number of per-key partitions currently held (tests and diagnostics).</summary>
    internal int PartitionCount => _partitions.Count;

    public DenialDecision Decide(DenialKey key)
    {
        var partition = PartitionFor(key);
        return partition.Decide();
    }

    public void Dispose()
    {
        foreach (var partition in _partitions.Values.Concat(_overflow.Values))
        {
            partition.Dispose();
        }

        _partitions.Clear();
        _overflow.Clear();
    }

    private Partition PartitionFor(DenialKey key)
    {
        if (_partitions.TryGetValue(key, out var existing))
        {
            return existing;
        }

        if (_partitions.Count >= _options.MaxPartitions)
        {
            EvictIdlePartitions();
        }

        if (_partitions.Count < _options.MaxPartitions)
        {
            var created = new Partition(_options);
            var stored = _partitions.GetOrAdd(key, created);
            if (!ReferenceEquals(stored, created))
            {
                created.Dispose();
            }

            return stored;
        }

        return _overflow.GetOrAdd(key.Action, static (_, options) => new Partition(options), _options);
    }

    /// <summary>Removes partitions idle for at least one window (at most once per window, so a flood cannot make it O(n²)).</summary>
    private void EvictIdlePartitions()
    {
        var now = Stopwatch.GetTimestamp();
        lock (_evictionLock)
        {
            if (_lastEvictionTimestamp != 0 && Stopwatch.GetElapsedTime(_lastEvictionTimestamp, now) < _options.Window)
            {
                return;
            }

            _lastEvictionTimestamp = now;

            // An evicted limiter is not disposed: a concurrent caller may still hold it (it has no timer, the GC reclaims it).
            foreach (var (key, partition) in _partitions)
            {
                if (partition.IdleFor(now) >= _options.Window)
                {
                    _partitions.TryRemove(new KeyValuePair<DenialKey, Partition>(key, partition));
                }
            }
        }
    }

    private sealed class Partition : IDisposable
    {
        private readonly FixedWindowRateLimiter _limiter;

        private readonly object _gate = new();

        private bool _throttledReported;

        private long _lastSeenTimestamp = Stopwatch.GetTimestamp();

        public Partition(DenialFloodControlOptions options)
        {
            // No auto-replenishment timer per partition: the window is renewed on demand (TryReplenish) when it has elapsed.
            _limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit = options.PermitLimit,
                Window = options.Window,
                QueueLimit = 0,
                AutoReplenishment = false,
            });
        }

        public TimeSpan IdleFor(long now) => Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastSeenTimestamp), now);

        public DenialDecision Decide()
        {
            lock (_gate)
            {
                Interlocked.Exchange(ref _lastSeenTimestamp, Stopwatch.GetTimestamp());
                _limiter.TryReplenish();
                using var lease = _limiter.AttemptAcquire();
                if (lease.IsAcquired)
                {
                    // A permit in this window means the window is new or not yet exhausted: the next suppression reports again.
                    _throttledReported = false;
                    return DenialDecision.Write;
                }

                if (_throttledReported)
                {
                    return DenialDecision.Suppress;
                }

                _throttledReported = true;
                return DenialDecision.WriteThrottled;
            }
        }

        public void Dispose() => _limiter.Dispose();
    }
}
