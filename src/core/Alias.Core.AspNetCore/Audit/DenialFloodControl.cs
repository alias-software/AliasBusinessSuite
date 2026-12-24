using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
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
/// company (only when trusted), target (<see cref="DenialFloodControl.SubjectKey"/> of a failed login's submitted name,
/// whether or not the account exists) and whether the actor is anonymous (its partition pool).
/// </summary>
internal readonly record struct DenialKey(string Action, string Actor, Guid? CompanyId, string? Target = null, bool Anonymous = false);

/// <summary>
/// Denial-audit flood control (T03 security S-05, T04 brief item 5, security review round 2 F-02/F-03, lead rules of
/// 2026-12-24): one <see cref="FixedWindowRateLimiter"/> (System.Threading.RateLimiting) per <see cref="DenialKey"/>.
/// <list type="number">
/// <item>The first <see cref="DenialFloodControlOptions.PermitLimit"/> denials per key per
/// <see cref="DenialFloodControlOptions.Window"/> are always written (a key's first window starts at its first denial);
/// the first denial beyond the limit yields <see cref="DenialDecision.WriteThrottled"/>, which reports how many of the
/// key's denials were suppressed since its previous throttled row; later ones <see cref="DenialDecision.Suppress"/>.</item>
/// <item>Every failed login is keyed (action, actor, keyed hash of the normalised submitted name) whether or not the
/// account exists: known and unknown names follow exactly the same path.</item>
/// <item>Per-actor cap by LRU eviction: when an actor holds <see cref="DenialFloodControlOptions.MaxPartitionsPerActor"/>
/// partitions and a new key arrives, the actor's least-recently-used partition is dropped and the new key gets its own
/// fresh partition. An evicted key that comes back starts a fresh window (errs on the side of writing).</item>
/// <item>Two pools, authenticated and system actors, and anonymous actors, each of at most
/// <see cref="DenialFloodControlOptions.MaxPartitions"/> keys. When a pool is full, partitions idle for a whole window
/// are swept (at most once per window); if it is still full, further keys of that pool share one limiter per action and
/// a warning is logged once each time the pool enters this overflow mode (EventId 4103).</item>
/// </list>
/// Single-host state (singleton), not shared between processes. Success rows never pass through here. Residuals
/// (handover): rotating names keeps each name's first denials written (bounded by cap × limit × windows, each row a real
/// attempt); a suppressed count is lost when its partition is evicted; writing or skipping an INSERT takes different time.
/// </summary>
internal sealed class DenialFloodControl : IDisposable
{
    private static readonly Action<ILogger, string, int, Exception?> LogOverflow = LoggerMessage.Define<string, int>(
        LogLevel.Warning,
        new EventId(4103, "AuditDenialFloodOverflow"),
        "Denial flood control: the {Pool} partition pool is full ({MaxPartitions} keys); further keys share one limiter per action.");

    private readonly DenialFloodControlOptions _options;

    private readonly ILogger _logger;

    private readonly byte[] _subjectHashKey = RandomNumberGenerator.GetBytes(32);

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

    /// <summary>
    /// A keyed hash (HMAC-SHA-256 with a random key of this process, first 16 bytes as hex) of a denial's subject, e.g. the
    /// normalised user name of a failed login. Used only inside the in-memory key: never stored, logged or returned to a
    /// caller, and not comparable across processes or restarts.
    /// </summary>
    public string SubjectKey(string subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        Span<byte> hash = stackalloc byte[HMACSHA256.HashSizeInBytes];
        HMACSHA256.HashData(_subjectHashKey, Encoding.UTF8.GetBytes(subject), hash);
        return Convert.ToHexString(hash[..16]);
    }

    public DenialDecision Decide(DenialKey key) => Decide(key, out _);

    /// <param name="key">The denial's key.</param>
    /// <param name="suppressed">For <see cref="DenialDecision.WriteThrottled"/>: denials of the key suppressed since its
    /// previous throttled row (0 when none is known); otherwise 0.</param>
    public DenialDecision Decide(DenialKey key, out int suppressed)
    {
        var pool = key.Anonymous ? _anonymous : _authenticated;
        return PartitionFor(pool, key).Decide(Interlocked.Increment(ref pool.UseSequence), out suppressed);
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

        EvictLeastRecentlyUsedOfActor(pool, key.Actor);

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
                pool.Track(key);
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

    /// <summary>At the per-actor cap, drops the actor's least-recently-used partitions until a new key fits.</summary>
    private void EvictLeastRecentlyUsedOfActor(Pool pool, string actor)
    {
        if (!pool.PerActor.TryGetValue(actor, out var state))
        {
            return;
        }

        lock (state.Gate)
        {
            while (state.Keys.Count >= _options.MaxPartitionsPerActor)
            {
                DenialKey? oldest = null;
                var oldestUse = long.MaxValue;
                foreach (var key in state.Keys)
                {
                    var lastUse = pool.Partitions.TryGetValue(key, out var partition) ? partition.LastUse : long.MinValue;
                    if (lastUse < oldestUse)
                    {
                        oldest = key;
                        oldestUse = lastUse;
                    }
                }

                if (oldest is not { } evicted)
                {
                    return;
                }

                // Not disposed: a concurrent caller may still hold it (it has no timer, the GC reclaims it).
                pool.Partitions.TryRemove(evicted, out _);
                state.Keys.Remove(evicted);
            }
        }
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
                    pool.Untrack(key);
                }
            }
        }
    }

    /// <summary>One partition pool: per-key partitions, per-action overflow limiters and the keys held per actor.</summary>
    private sealed class Pool : IDisposable
    {
        /// <summary>1 while the pool is in overflow mode (a key found no free partition), 0 otherwise.</summary>
        public int InOverflow;

        /// <summary>Monotonic use counter: a partition's last use orders the per-actor LRU eviction.</summary>
        public long UseSequence;

        public long LastEvictionTimestamp;

        public Pool(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public ConcurrentDictionary<DenialKey, Partition> Partitions { get; } = new();

        public ConcurrentDictionary<string, Partition> Overflow { get; } = new(StringComparer.Ordinal);

        /// <summary>Keys held per actor (approximate under races; only bounds memory per actor).</summary>
        public ConcurrentDictionary<string, ActorState> PerActor { get; } = new(StringComparer.Ordinal);

        public object EvictionLock { get; } = new();

        public void Track(DenialKey key)
        {
            var state = PerActor.GetOrAdd(key.Actor, static _ => new ActorState());
            lock (state.Gate)
            {
                state.Keys.Add(key);
            }
        }

        public void Untrack(DenialKey key)
        {
            if (!PerActor.TryGetValue(key.Actor, out var state))
            {
                return;
            }

            lock (state.Gate)
            {
                state.Keys.Remove(key);
                if (state.Keys.Count == 0)
                {
                    PerActor.TryRemove(new KeyValuePair<string, ActorState>(key.Actor, state));
                }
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

    /// <summary>The live keys of one actor (guarded by <see cref="Gate"/>).</summary>
    private sealed class ActorState
    {
        public object Gate { get; } = new();

        public HashSet<DenialKey> Keys { get; } = new();
    }

    private sealed class Partition : IDisposable
    {
        private readonly FixedWindowRateLimiter _limiter;

        private readonly object _gate = new();

        private bool _throttledReported;

        private int _unreported;

        private long _lastUse;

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

        /// <summary>Pool use sequence number of the last decision (LRU order).</summary>
        public long LastUse => Interlocked.Read(ref _lastUse);

        public TimeSpan IdleFor(long now) => Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastSeenTimestamp), now);

        public DenialDecision Decide(long use, out int suppressed)
        {
            lock (_gate)
            {
                suppressed = 0;
                Interlocked.Exchange(ref _lastUse, use);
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
