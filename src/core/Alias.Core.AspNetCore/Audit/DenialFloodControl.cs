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

/// <summary>Key of an actor's aggregate ceiling: action, actor and company (the key's trusted company, or null).</summary>
internal readonly record struct AggregateKey(string Action, string Actor, Guid? CompanyId);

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
/// fresh partition. An evicted key that comes back starts a fresh window (errs on the side of writing); its unreported
/// suppressed count moves to the actor's aggregate.</item>
/// <item>Aggregate ceiling per (action, actor, company), outside the LRU set (company = the key's trusted company, else
/// null; memberships bound these keys): for a key with a company or a target, every denial its partition decides to
/// write also consumes one of <c>MaxPartitionsPerActor × PermitLimit</c> permits per window (suppressed repeats consume
/// nothing). When it is spent, one throttled row is written for that window (with the suppressed count) and further
/// denials of the actor in that company, including first denials for new targets, are suppressed until the window
/// renews. Per actor, action, company and window: at most the aggregate limit written denials, plus one throttled row
/// per key that reached its own limit (at most aggregate limit / PermitLimit), plus one aggregate throttled row; the
/// pools bound the total.</item>
/// <item>Two pools, authenticated and system actors, and anonymous actors, each of at most
/// <see cref="DenialFloodControlOptions.MaxPartitions"/> keys. When a pool is full, partitions idle for a whole window
/// are swept (at most once per window); if it is still full, further keys of that pool share one limiter per action and
/// a warning is logged once each time the pool enters this overflow mode (EventId 4103). The aggregates are bounded the
/// same way: a key with a company or a target whose aggregate finds no slot after the sweep also goes to that per-action
/// limiter (never to an uncapped partition). A key whose aggregate is spent still marks its partition as used, so the
/// sweep does not drop it while the aggregate stays alive.</item>
/// </list>
/// Single-host state (singleton), not shared between processes. Success rows never pass through here. Residuals
/// (handover): an actor rotating names gets each name's first denials written until its aggregate is spent, then nothing
/// but one summarising throttled row until the window renews; a suppressed count is reported only by a later throttled
/// row (no time-based flush) and is lost when an idle aggregate is swept; writing or skipping an INSERT takes different
/// time.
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
        var use = Interlocked.Increment(ref pool.UseSequence);
        if (key.CompanyId is null && key.Target is null)
        {
            return PartitionFor(pool, key).Decide(use, out suppressed);
        }

        // The actor's aggregate ceiling for this company. No aggregate slot left after the sweep: the key has no ceiling of
        // its own, so it shares the pool's per-action overflow limiter (P-01), never a fresh uncapped partition.
        var aggregate = AggregateFor(pool, key);
        if (aggregate is null)
        {
            return OverflowFor(pool, key.Action, aggregates: true).Decide(use, out suppressed);
        }

        // Once spent: one throttled row for the window, then nothing. The key's partition still counts as used, so it is
        // not swept as idle while its aggregate stays alive.
        if (aggregate.WhenSpent(out suppressed) is { } spent)
        {
            if (pool.Partitions.TryGetValue(key, out var held))
            {
                held.Touch(use);
            }

            return spent;
        }

        var decision = PartitionFor(pool, key).Decide(use, out suppressed);

        // Only written denials consume the aggregate. A concurrent caller may have taken the last permit meanwhile: then
        // the throttled row or a counted suppression, decided atomically with the attempt (N-A: never an uncounted drop).
        if (decision == DenialDecision.Write)
        {
            return aggregate.ConsumeOrWhenSpent(out suppressed) ?? DenialDecision.Write;
        }

        if (decision == DenialDecision.WriteThrottled)
        {
            suppressed = SaturatingAdd(suppressed, aggregate.TakeUnreported());
        }

        return decision;
    }

    public void Dispose()
    {
        _authenticated.Dispose();
        _anonymous.Dispose();
    }

    private static int SaturatingAdd(int a, int b) => (int)Math.Min(int.MaxValue, (long)a + b);

    /// <summary>
    /// The (action, actor, company) aggregate limiter, created on first use. At most <see cref="DenialFloodControlOptions.MaxPartitions"/>
    /// per pool (idle ones are swept with the partitions); null when the pool's aggregates are still full after the sweep:
    /// the caller then sends the key to the pool's per-action overflow limiter (<see cref="OverflowFor"/>).
    /// </summary>
    private Aggregate? AggregateFor(Pool pool, DenialKey key)
    {
        var aggregateKey = new AggregateKey(key.Action, key.Actor, key.CompanyId);
        if (pool.Aggregates.TryGetValue(aggregateKey, out var existing))
        {
            return existing;
        }

        if (Volatile.Read(ref pool.AggregateCount) >= _options.MaxPartitions)
        {
            EvictIdlePartitions(pool);
            if (Volatile.Read(ref pool.AggregateCount) >= _options.MaxPartitions)
            {
                return null;
            }
        }

        var limit = (int)Math.Min(int.MaxValue, (long)_options.MaxPartitionsPerActor * _options.PermitLimit);
        var created = new Aggregate(limit, _options.Window);
        var stored = pool.Aggregates.GetOrAdd(aggregateKey, created);
        if (ReferenceEquals(stored, created))
        {
            Interlocked.Increment(ref pool.AggregateCount);
            Interlocked.Exchange(ref pool.AggregatesInOverflow, 0);
        }
        else
        {
            created.Dispose();
        }

        return stored;
    }

    /// <summary>Moves an evicted partition's unreported suppressed count to its actor's aggregate (if any).</summary>
    private static void ReportEvicted(Pool pool, DenialKey key, Partition partition)
    {
        var unreported = partition.TakeUnreported();
        if (unreported > 0 && pool.Aggregates.TryGetValue(new AggregateKey(key.Action, key.Actor, key.CompanyId), out var aggregate))
        {
            aggregate.AddUnreported(unreported);
        }
    }

    private Partition PartitionFor(Pool pool, DenialKey key)
    {
        if (pool.Partitions.TryGetValue(key, out var existing))
        {
            return existing;
        }

        if (Volatile.Read(ref pool.PartitionCount) >= _options.MaxPartitions)
        {
            EvictIdlePartitions(pool);
        }

        // N-B: the actor's least-recently-used partition is evicted only when the new key then gets a partition: the pool
        // has room, or the actor is at its cap so the eviction frees one of its own slots. A pool full of other keys sends
        // the key to overflow without touching the actor's partitions. (A concurrent caller can still take the freed slot
        // between the eviction and the insert; the key then goes to overflow, which is bounded.)
        var freedByActor = pool.IsAtCap(key.Actor, _options.MaxPartitionsPerActor) ? 1 : 0;
        if (Volatile.Read(ref pool.PartitionCount) - freedByActor >= _options.MaxPartitions)
        {
            return OverflowFor(pool, key.Action, aggregates: false);
        }

        EvictLeastRecentlyUsedOfActor(pool, key.Actor);
        if (Volatile.Read(ref pool.PartitionCount) >= _options.MaxPartitions)
        {
            return OverflowFor(pool, key.Action, aggregates: false);
        }

        var created = new Partition(_options.PermitLimit, _options.Window);
        var stored = pool.Partitions.GetOrAdd(key, created);
        if (ReferenceEquals(stored, created))
        {
            Interlocked.Increment(ref pool.PartitionCount);
            pool.Track(key);
            Interlocked.Exchange(ref pool.InOverflow, 0);
        }
        else
        {
            created.Dispose();
        }

        return stored;
    }

    /// <summary>
    /// The pool's shared limiter for <paramref name="action"/>, used when the pool has no free partition
    /// (<paramref name="aggregates"/> false) or no free aggregate slot (true); logs EventId 4103 once each time the pool's
    /// partitions or aggregates enter overflow mode.
    /// </summary>
    private Partition OverflowFor(Pool pool, string action, bool aggregates)
    {
        var entered = aggregates
            ? Interlocked.Exchange(ref pool.AggregatesInOverflow, 1) == 0
            : Interlocked.Exchange(ref pool.InOverflow, 1) == 0;
        if (entered)
        {
            LogOverflow(_logger, aggregates ? pool.Name + " aggregate" : pool.Name, _options.MaxPartitions, null);
        }

        return pool.Overflow.GetOrAdd(action, static (_, options) => new Partition(options.PermitLimit, options.Window), _options);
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
                if (pool.Partitions.TryRemove(evicted, out var removed))
                {
                    Interlocked.Decrement(ref pool.PartitionCount);
                    ReportEvicted(pool, evicted, removed);
                }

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
                    Interlocked.Decrement(ref pool.PartitionCount);
                    ReportEvicted(pool, key, partition);
                    pool.Untrack(key);
                }
            }

            // Aggregates idle for a whole window: their window is over (an unreported count there is dropped, residual).
            foreach (var (key, aggregate) in pool.Aggregates)
            {
                if (aggregate.IdleFor(now) >= _options.Window
                    && pool.Aggregates.TryRemove(new KeyValuePair<AggregateKey, Aggregate>(key, aggregate)))
                {
                    Interlocked.Decrement(ref pool.AggregateCount);
                }
            }
        }
    }

    /// <summary>One partition pool: per-key partitions, per-action overflow limiters and the keys held per actor.</summary>
    private sealed class Pool : IDisposable
    {
        /// <summary>1 while the pool is in overflow mode (a key found no free partition), 0 otherwise.</summary>
        public int InOverflow;

        /// <summary>1 while the pool's aggregates are in overflow mode (a key found no free aggregate slot), 0 otherwise.</summary>
        public int AggregatesInOverflow;

        /// <summary>Entries of <see cref="Partitions"/>, kept with Interlocked on every successful add and remove (N-C: the hot
        /// path does not take <see cref="ConcurrentDictionary{TKey, TValue}.Count"/>, which locks every bucket).</summary>
        public int PartitionCount;

        /// <summary>Entries of <see cref="Aggregates"/>, kept like <see cref="PartitionCount"/>.</summary>
        public int AggregateCount;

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

        /// <summary>Aggregate ceiling per (action, actor, company): never evicted by the per-actor LRU, only by the idle sweep.</summary>
        public ConcurrentDictionary<AggregateKey, Aggregate> Aggregates { get; } = new();

        /// <summary>Keys held per actor (approximate under races; only bounds memory per actor).</summary>
        public ConcurrentDictionary<string, ActorState> PerActor { get; } = new(StringComparer.Ordinal);

        public object EvictionLock { get; } = new();

        /// <summary>
        /// Records a key created in <see cref="Partitions"/> (called after its GetOrAdd). Retries when the actor's state was
        /// removed by a concurrent <see cref="Untrack"/> between the lookup and the lock, so the key is never recorded in a
        /// state that is no longer the actor's.
        /// </summary>
        public void Track(DenialKey key)
        {
            while (true)
            {
                var state = PerActor.GetOrAdd(key.Actor, static _ => new ActorState());
                lock (state.Gate)
                {
                    if (PerActor.TryGetValue(key.Actor, out var current) && ReferenceEquals(current, state))
                    {
                        state.Keys.Add(key);
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// Forgets a key after the idle sweep removed its partition (L-B). A creator may have added a new partition for the
        /// same key between that removal and this call (GetOrAdd, then <see cref="Track"/>): the key is then kept, so the
        /// new partition stays under the per-actor cap. Both run under the actor's gate, so either order is safe.
        /// </summary>
        public void Untrack(DenialKey key)
        {
            if (!PerActor.TryGetValue(key.Actor, out var state))
            {
                return;
            }

            lock (state.Gate)
            {
                if (Partitions.ContainsKey(key))
                {
                    return;
                }

                state.Keys.Remove(key);
                if (state.Keys.Count == 0)
                {
                    PerActor.TryRemove(new KeyValuePair<string, ActorState>(key.Actor, state));
                }
            }
        }

        /// <summary>True when <paramref name="actor"/> holds at least <paramref name="cap"/> keys.</summary>
        public bool IsAtCap(string actor, int cap)
        {
            if (!PerActor.TryGetValue(actor, out var state))
            {
                return false;
            }

            lock (state.Gate)
            {
                return state.Keys.Count >= cap;
            }
        }

        public void Dispose()
        {
            foreach (var partition in Partitions.Values.Concat(Overflow.Values))
            {
                partition.Dispose();
            }

            foreach (var aggregate in Aggregates.Values)
            {
                aggregate.Dispose();
            }

            Partitions.Clear();
            Overflow.Clear();
            Aggregates.Clear();
            PerActor.Clear();
            PartitionCount = 0;
            AggregateCount = 0;
        }
    }

    /// <summary>
    /// The aggregate ceiling of one (action, actor, company): a fixed-window limiter whose permits are consumed only by
    /// written denials, the once-per-window throttled report when it is spent, and the suppressed count to report.
    /// </summary>
    private sealed class Aggregate : IDisposable
    {
        private readonly FixedWindowRateLimiter _limiter;

        private readonly object _gate = new();

        private bool _throttledReported;

        private int _unreported;

        private long _lastSeenTimestamp = Stopwatch.GetTimestamp();

        public Aggregate(int permitLimit, TimeSpan window)
        {
            _limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = false,
            });
        }

        public TimeSpan IdleFor(long now) => Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastSeenTimestamp), now);

        /// <summary>
        /// Null while the window has permits left; once spent, <see cref="DenialDecision.WriteThrottled"/> for the first
        /// denial of the window (with the suppressed count) and <see cref="DenialDecision.Suppress"/> afterwards.
        /// </summary>
        public DenialDecision? WhenSpent(out int suppressed)
        {
            lock (_gate)
            {
                suppressed = 0;
                Interlocked.Exchange(ref _lastSeenTimestamp, Stopwatch.GetTimestamp());
                _limiter.TryReplenish();
                if (_limiter.GetStatistics()?.CurrentAvailablePermits > 0)
                {
                    _throttledReported = false;
                    return null;
                }

                return Spent(out suppressed);
            }
        }

        /// <summary>
        /// Takes one permit for a denial its partition decided to write: null when taken (write it); otherwise, under the
        /// same lock, what <see cref="WhenSpent"/> decides (the throttled row once, then a counted suppression). The window
        /// is renewed first, so it cannot renew between the attempt and the decision (N-A).
        /// </summary>
        public DenialDecision? ConsumeOrWhenSpent(out int suppressed)
        {
            lock (_gate)
            {
                Interlocked.Exchange(ref _lastSeenTimestamp, Stopwatch.GetTimestamp());
                _limiter.TryReplenish();
                using (var lease = _limiter.AttemptAcquire())
                {
                    if (lease.IsAcquired)
                    {
                        suppressed = 0;
                        _throttledReported = false;
                        return null;
                    }
                }

                return Spent(out suppressed);
            }
        }

        public int TakeUnreported()
        {
            lock (_gate)
            {
                var unreported = _unreported;
                _unreported = 0;
                return unreported;
            }
        }

        public void AddUnreported(int count)
        {
            lock (_gate)
            {
                _unreported = SaturatingAdd(_unreported, count);
            }
        }

        public void Dispose() => _limiter.Dispose();

        /// <summary>The spent window's decision (caller holds the gate): the throttled row once, then counted suppressions.</summary>
        private DenialDecision Spent(out int suppressed)
        {
            if (_throttledReported)
            {
                suppressed = 0;
                _unreported = SaturatingAdd(_unreported, 1);
                return DenialDecision.Suppress;
            }

            _throttledReported = true;
            suppressed = _unreported;
            _unreported = 0;
            return DenialDecision.WriteThrottled;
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

        public Partition(int permitLimit, TimeSpan window)
        {
            // No auto-replenishment timer per partition: the window is renewed on demand (TryReplenish) when it has elapsed.
            _limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = false,
            });
        }

        /// <summary>Pool use sequence number of the last decision (LRU order).</summary>
        public long LastUse => Interlocked.Read(ref _lastUse);

        public TimeSpan IdleFor(long now) => Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastSeenTimestamp), now);

        /// <summary>Records a use without a decision (its key's aggregate is spent): keeps the LRU order and the idle time.</summary>
        public void Touch(long use)
        {
            Interlocked.Exchange(ref _lastUse, use);
            Interlocked.Exchange(ref _lastSeenTimestamp, Stopwatch.GetTimestamp());
        }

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
                    _unreported = SaturatingAdd(_unreported, 1);
                    return DenialDecision.Suppress;
                }

                _throttledReported = true;
                suppressed = _unreported;
                _unreported = 0;
                return DenialDecision.WriteThrottled;
            }
        }

        /// <summary>Returns and clears the suppressed count not yet reported by a throttled row.</summary>
        public int TakeUnreported()
        {
            lock (_gate)
            {
                var unreported = _unreported;
                _unreported = 0;
                return unreported;
            }
        }

        public void Dispose() => _limiter.Dispose();
    }
}
