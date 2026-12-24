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
/// known or not; security review round 2 F-03 and scan) and whether the actor is anonymous (its partition pool, F-02).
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
/// <item>A targeted key (a failed login's subject) is decided by the network's own key first (action, actor), whatever the
/// subject, so distinct names cannot multiply the network's rows; once that key is spent, the subject's key gives a second
/// chance: the subject's first denial of a window is only a sighting, the next ones are written up to the limit (a brute
/// force repeats a name, a junk-name flood does not). Known and unknown names are treated alike (keyed hash).</item>
/// <item>One actor holds at most <see cref="DenialFloodControlOptions.MaxPartitionsPerActor"/> live keys. At the cap its
/// partitions idle for a whole window are swept (at most once per actor per window); if it is still at the cap, its
/// further keys collapse: without a target to one limiter per action without company, with a target to one constant
/// other-subject key per action (never onto the network's own key). So rotating company ids or names cannot multiply its
/// limit or fill the pool. The caller puts a company in the key only when it is trusted.</item>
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

    private readonly byte[] _subjectHashKey = RandomNumberGenerator.GetBytes(32);

    /// <summary>Target of the shared key that over-cap targeted keys of one actor collapse to.</summary>
    internal const string OtherTarget = "(other-subject)";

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
        if (key.Target is null)
        {
            return PartitionFor(pool, key).Decide(out suppressed, countSuppressed: true);
        }

        // Targeted (a failed login's subject key): the network's own key first, whatever the subject, so distinct names
        // cannot multiply the network's rows. Once it is spent, the subject's key gives a second chance from the subject's
        // second attempt in its window (a brute force repeats a name; a junk-name flood does not).
        var network = PartitionFor(pool, key with { Target = null });
        var decision = network.Decide(out suppressed, countSuppressed: false);
        if (decision != DenialDecision.Suppress)
        {
            return decision;
        }

        if (PartitionFor(pool, key).DecideRepeat() == DenialDecision.Write)
        {
            return DenialDecision.Write;
        }

        network.CountSuppressed();
        return DenialDecision.Suppress;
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

        // Per-actor bound (live partitions only): when the actor holds its share, its partitions idle for a whole window are
        // swept first; if it still holds its share, its new keys collapse: an untargeted key to (action, actor) without
        // company, a targeted one to the constant other-target key (never onto the network's own key).
        if ((key.CompanyId is not null || key.Target is not null) && !HasRoomFor(pool, key.Actor))
        {
            key = key.Target is null ? key with { CompanyId = null } : key with { CompanyId = null, Target = OtherTarget };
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
            var created = new Partition(_options, repeatOnly: key.Target is not null);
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

        return pool.Overflow.GetOrAdd(key.Action, static (_, options) => new Partition(options, repeatOnly: false), _options);
    }

    /// <summary>
    /// True when <paramref name="actor"/> holds fewer than <see cref="DenialFloodControlOptions.MaxPartitionsPerActor"/>
    /// live partitions. At the cap, the actor's partitions idle for at least one window are removed first (at most one such
    /// sweep per actor per window), so an actor that reached its cap once is not collapsed for ever.
    /// </summary>
    private bool HasRoomFor(Pool pool, string actor)
    {
        if (!pool.PerActor.TryGetValue(actor, out var state))
        {
            return true;
        }

        lock (state.Gate)
        {
            if (state.Keys.Count < _options.MaxPartitionsPerActor)
            {
                return true;
            }

            var now = Stopwatch.GetTimestamp();
            if (state.LastSweepTimestamp != 0 && Stopwatch.GetElapsedTime(state.LastSweepTimestamp, now) < _options.Window)
            {
                return false;
            }

            state.LastSweepTimestamp = now;
            foreach (var key in state.Keys.ToList())
            {
                if (!pool.Partitions.TryGetValue(key, out var partition))
                {
                    state.Keys.Remove(key);
                }
                else if (partition.IdleFor(now) >= _options.Window
                    && pool.Partitions.TryRemove(new KeyValuePair<DenialKey, Partition>(key, partition)))
                {
                    state.Keys.Remove(key);
                }
            }

            return state.Keys.Count < _options.MaxPartitionsPerActor;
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

    /// <summary>The live keys of one actor and the time of its last idle sweep (guarded by <see cref="Gate"/>).</summary>
    private sealed class ActorState
    {
        public object Gate { get; } = new();

        public HashSet<DenialKey> Keys { get; } = new();

        public long LastSweepTimestamp { get; set; }
    }

    private sealed class Partition : IDisposable
    {
        private readonly FixedWindowRateLimiter _limiter;

        /// <summary>Permits of a fresh window (a repeat-only partition has one more: the sighting).</summary>
        private readonly int _windowPermits;

        private readonly object _gate = new();

        private bool _throttledReported;

        private int _unreported;

        private long _lastSeenTimestamp = Stopwatch.GetTimestamp();

        /// <param name="options">Limit and window.</param>
        /// <param name="repeatOnly">A subject's second-chance partition: its first denial of a window is only a sighting.</param>
        public Partition(DenialFloodControlOptions options, bool repeatOnly)
        {
            _windowPermits = repeatOnly ? options.PermitLimit + 1 : options.PermitLimit;

            // No auto-replenishment timer per partition: the window is renewed on demand (TryReplenish) when it has elapsed.
            _limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit = _windowPermits,
                Window = options.Window,
                QueueLimit = 0,
                AutoReplenishment = false,
            });
        }

        public TimeSpan IdleFor(long now) => Stopwatch.GetElapsedTime(Interlocked.Read(ref _lastSeenTimestamp), now);

        /// <summary>
        /// Second-chance decision of a subject's partition: the first denial of its window is a sighting (suppressed), the
        /// next ones are written up to the limit.
        /// </summary>
        public DenialDecision DecideRepeat()
        {
            lock (_gate)
            {
                Interlocked.Exchange(ref _lastSeenTimestamp, Stopwatch.GetTimestamp());
                _limiter.TryReplenish();
                var fresh = _limiter.GetStatistics()?.CurrentAvailablePermits == _windowPermits;
                using var lease = _limiter.AttemptAcquire();
                return lease.IsAcquired && !fresh ? DenialDecision.Write : DenialDecision.Suppress;
            }
        }

        /// <summary>Counts one suppressed denial for the next throttled row (when the decision was made elsewhere).</summary>
        public void CountSuppressed()
        {
            lock (_gate)
            {
                _unreported = _unreported == int.MaxValue ? int.MaxValue : _unreported + 1;
            }
        }

        public DenialDecision Decide(out int suppressed, bool countSuppressed)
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
                    if (countSuppressed)
                    {
                        _unreported = _unreported == int.MaxValue ? int.MaxValue : _unreported + 1;
                    }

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
