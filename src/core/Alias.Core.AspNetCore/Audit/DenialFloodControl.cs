using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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

/// <summary>
/// Flood-control key: action, actor (user id, system actor name, or for anonymous actors <c>ip:</c> and the client network),
/// company (only when trusted), target (the account a failed login aimed at, when known; security review round 2 F-03) and
/// whether the actor is anonymous (which partition pool it uses, F-02).
/// </summary>
internal readonly record struct DenialKey(string Action, string Actor, Guid? CompanyId, string? Target = null, bool Anonymous = false);

/// <summary>
/// Denial-audit flood control (T03 security S-05, T04 brief item 5): one <see cref="FixedWindowRateLimiter"/>
/// (System.Threading.RateLimiting) per <see cref="DenialKey"/>, at most <see cref="DenialFloodControlOptions.PermitLimit"/>
/// denial rows per key per <see cref="DenialFloodControlOptions.Window"/>; a key's first window starts at its first denial.
/// The first suppressed denial of a window yields <see cref="DenialDecision.WriteThrottled"/>, later ones
/// <see cref="DenialDecision.Suppress"/>; the next throttled row of the key reports how many were suppressed since its
/// previous throttled row (no time-based flush: the count of a key's last window is reported only if it is throttled
/// again, and is lost when its idle partition is evicted).
/// <list type="bullet">
/// <item>Two partition pools (security review round 2 F-02): authenticated and system actors, and anonymous actors. Each
/// holds at most <see cref="DenialFloodControlOptions.MaxPartitions"/> keys and has its own overflow limiters, so an
/// anonymous flood cannot push signed-in users into overflow.</item>
/// <item>One actor holds at most <see cref="DenialFloodControlOptions.MaxPartitionsPerActor"/> keys: its further keys drop
/// the company and the target and share one limiter per action (so rotating company ids or target accounts cannot
/// multiply its limit or fill the pool). The caller puts a company in the key only when it is trusted.</item>
/// <item>Keys idle for a whole window are evicted when a pool is full (at most one sweep per window); if it is still full,
/// further keys of that pool share one limiter per action with the same limit and window (memory stays bounded) and a
/// warning is logged once each time the pool enters this overflow mode (EventId 4103).</item>
/// </list>
/// Single-host state (singleton), not shared between processes. Success rows never pass through here.
/// </summary>
internal sealed class DenialFloodControl : IDisposable
{
    private static readonly Action<ILogger, string, int, Exception?> LogOverflow = LoggerMessage.Define<string, int>(
        LogLevel.Warning,
        new EventId(4103, "AuditDenialFloodOverflow"),
        "Denial flood control: the {Pool} partition pool is full ({MaxPartitions} keys); further keys share one limiter per action.");

    private readonly DenialFloodControlOptions _options;

    private readonly ILogger _logger;

    private readonly Pool _authenticated = new("authenticated");

    private readonly Pool _anonymous = new("anonymous");

    public DenialFloodControl(IOptions<DenialFloodControlOptions> options)
        : this(options, NullLogger<DenialFloodControl>.Instance)
    {
    }

    public DenialFloodControl(IOptions<DenialFloodControlOptions> options, ILogger<DenialFloodControl> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Number of per-key partitions currently held, both pools (tests and diagnostics).</summary>
    internal int PartitionCount => _authenticated.Partitions.Count + _anonymous.Partitions.Count;

    public DenialDecision Decide(DenialKey key) => Decide(key, out _);

    /// <param name="key">The denial's key.</param>
    /// <param name="suppressed">For <see cref="DenialDecision.WriteThrottled"/>: denials of the key suppressed since its
    /// previous throttled row (0 when none is known); otherwise 0.</param>
    public DenialDecision Decide(DenialKey key, out int suppressed)
    {
        var pool = key.Anonymous ? _anonymous : _authenticated;
        return PartitionFor(pool, key).Decide(out suppressed);
    }

    public void Dispose()
    {
        _authenticated.Dispose();
        _anonymous.Dispose();
    }

    private Partition PartitionFor(Pool pool, DenialKey key)
    {
        if (pool.Partitions.TryGetValue(key, out var existing))
        {
            return existing;
        }

        // Per-actor bound: once the actor holds its share, its new keys collapse to (action, actor) without company/target.
        if ((key.CompanyId is not null || key.Target is not null)
            && pool.PerActor.TryGetValue(key.Actor, out var held)
            && held >= _options.MaxPartitionsPerActor)
        {
            key = key with { CompanyId = null, Target = null };
            if (pool.Partitions.TryGetValue(key, out existing))
            {
                return existing;
            }
        }

        if (pool.Partitions.Count >= _options.MaxPartitions)
        {
            EvictIdlePartitions(pool);
        }

        if (pool.Partitions.Count < _options.MaxPartitions)
        {
            var created = new Partition(_options);
            var stored = pool.Partitions.GetOrAdd(key, created);
            if (ReferenceEquals(stored, created))
            {
                pool.PerActor.AddOrUpdate(key.Actor, 1, static (_, count) => count + 1);
                Interlocked.Exchange(ref pool.InOverflow, 0);
            }
            else
            {
                created.Dispose();
            }

            return stored;
        }

        if (Interlocked.Exchange(ref pool.InOverflow, 1) == 0)
        {
            LogOverflow(_logger, pool.Name, _options.MaxPartitions, null);
        }

        return pool.Overflow.GetOrAdd(key.Action, static (_, options) => new Partition(options), _options);
    }

    /// <summary>Removes partitions idle for at least one window (at most once per window, so a flood cannot make it O(n²)).</summary>
    private void EvictIdlePartitions(Pool pool)
    {
        var now = Stopwatch.GetTimestamp();
        lock (pool.EvictionLock)
        {
            if (pool.LastEvictionTimestamp != 0 && Stopwatch.GetElapsedTime(pool.LastEvictionTimestamp, now) < _options.Window)
            {
                return;
            }

            pool.LastEvictionTimestamp = now;

            // An evicted limiter is not disposed: a concurrent caller may still hold it (it has no timer, the GC reclaims it).
            foreach (var (key, partition) in pool.Partitions)
            {
                if (partition.IdleFor(now) >= _options.Window
                    && pool.Partitions.TryRemove(new KeyValuePair<DenialKey, Partition>(key, partition)))
                {
                    pool.ReleaseActorSlot(key.Actor);
                }
            }
        }
    }

    /// <summary>One partition pool: per-key partitions, per-action overflow limiters and per-actor partition counts.</summary>
    private sealed class Pool : IDisposable
    {
        /// <summary>1 while the pool is in overflow mode (a key found no free partition), 0 otherwise.</summary>
        public int InOverflow;

        public long LastEvictionTimestamp;

        public Pool(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public ConcurrentDictionary<DenialKey, Partition> Partitions { get; } = new();

        public ConcurrentDictionary<string, Partition> Overflow { get; } = new(StringComparer.Ordinal);

        /// <summary>Partitions held per actor (approximate under races; only bounds memory per actor).</summary>
        public ConcurrentDictionary<string, int> PerActor { get; } = new(StringComparer.Ordinal);

        public object EvictionLock { get; } = new();

        public void ReleaseActorSlot(string actor)
        {
            var remaining = PerActor.AddOrUpdate(actor, 0, static (_, count) => Math.Max(0, count - 1));
            if (remaining == 0)
            {
                PerActor.TryRemove(new KeyValuePair<string, int>(actor, 0));
            }
        }

        public void Dispose()
        {
            foreach (var partition in Partitions.Values.Concat(Overflow.Values))
            {
                partition.Dispose();
            }

            Partitions.Clear();
            Overflow.Clear();
            PerActor.Clear();
        }
    }

    private sealed class Partition : IDisposable
    {
        private readonly FixedWindowRateLimiter _limiter;

        private readonly object _gate = new();

        private bool _throttledReported;

        private int _unreported;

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

        public DenialDecision Decide(out int suppressed)
        {
            lock (_gate)
            {
                suppressed = 0;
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
                    _unreported = _unreported == int.MaxValue ? int.MaxValue : _unreported + 1;
                    return DenialDecision.Suppress;
                }

                _throttledReported = true;
                suppressed = _unreported;
                _unreported = 0;
                return DenialDecision.WriteThrottled;
            }
        }

        public void Dispose() => _limiter.Dispose();
    }
}
