using System.Net;
using Alias.Core.AspNetCore.Audit;
using Alias.Core.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Alias.Core.Tests;

/// <summary>
/// AT-M1-08 / S-05 / R3-1 unit (T04 items 4 and 5, lead decisions 2 and 6, T03 follow-up R3-1): client-IP truncation,
/// denial flood-control decisions and the session_replication_role parameter-privilege violation, without a database.
/// </summary>
public sealed class AuditClientIpAndFloodControlTests
{
    [Theory(DisplayName = "AT-M1-08 unit: client IP truncation (IPv4 /24, IPv6 /48 compressed without suffix, IPv4-mapped as IPv4, scope id dropped)")]
    [InlineData("192.0.2.77", "192.0.2.0")]
    [InlineData("10.0.0.0", "10.0.0.0")]
    [InlineData("255.255.255.255", "255.255.255.0")]
    [InlineData("2001:db8:abcd:1234:5678:9abc:def0:1", "2001:db8:abcd::")]
    [InlineData("2001:db8:abcd:ffff::1", "2001:db8:abcd::")]
    [InlineData("fe80::1%3", "fe80::")]
    [InlineData("::1", "::")]
    [InlineData("::ffff:198.51.100.200", "198.51.100.0")]
    public void TruncatesAddresses(string address, string expected)
    {
        Assert.Equal(expected, ClientIpTruncation.Truncate(IPAddress.Parse(address)));
    }

    [Fact(DisplayName = "AT-M1-08 unit: client IP truncation honours configured prefixes and a null address")]
    public void ConfiguredPrefixes()
    {
        Assert.Null(ClientIpTruncation.Truncate(null));
        Assert.Equal("192.0.0.0", ClientIpTruncation.Truncate(IPAddress.Parse("192.0.2.77"), ipv4PrefixLength: 16));
        Assert.Equal("192.0.2.64", ClientIpTruncation.Truncate(IPAddress.Parse("192.0.2.77"), ipv4PrefixLength: 26));
        Assert.Equal("2001:db8::", ClientIpTruncation.Truncate(IPAddress.Parse("2001:db8:abcd::1"), ipv6PrefixLength: 32));
    }

    [Fact(DisplayName = "S-05 unit: per key at most PermitLimit writes, then one throttled row, then suppression; other keys unaffected")]
    public void PerKeyDecisions()
    {
        using var control = Control(limit: 3, window: TimeSpan.FromMinutes(5), maxPartitions: 100);
        var key = new DenialKey("core.authorization.denied", "user-a", Guid.CreateVersion7());

        var decisions = Enumerable.Range(0, 6).Select(_ => control.Decide(key)).ToList();

        Assert.Equal(
            new[] { DenialDecision.Write, DenialDecision.Write, DenialDecision.Write, DenialDecision.WriteThrottled, DenialDecision.Suppress, DenialDecision.Suppress },
            decisions);
        Assert.Equal(DenialDecision.Write, control.Decide(key with { Actor = "user-b" }));
        Assert.Equal(DenialDecision.Write, control.Decide(key with { CompanyId = Guid.CreateVersion7() }));
        Assert.Equal(DenialDecision.Write, control.Decide(key with { Action = "core.antiforgery.rejected" }));
    }

    [Fact(DisplayName = "S-05 unit: after the window the key writes again, reports its next throttling once more, with the count suppressed meanwhile")]
    public async Task WindowRenews()
    {
        // L-6: a 2 s window and an elapsed-time guard (inconclusive = failed, never passed) instead of sub-second timing.
        var window = TimeSpan.FromSeconds(2);
        using var control = Control(limit: 1, window: window, maxPartitions: 100);
        var key = new DenialKey("t04.unit", "user-a", null);

        var phase1 = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(DenialDecision.Write, control.Decide(key));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(key, out var first));
        Assert.Equal(DenialDecision.Suppress, control.Decide(key));
        Assert.Equal(DenialDecision.Suppress, control.Decide(key));
        Assert.True(phase1.Elapsed < window, $"inconclusive: phase 1 took {phase1.Elapsed}, longer than the {window} window");
        Assert.Equal(0, first);

        await Task.Delay(window + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.Equal(DenialDecision.Write, control.Decide(key));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(key, out var second));
        Assert.Equal(DenialDecision.Suppress, control.Decide(key));
        Assert.Equal(2, second);
    }

    [Fact(DisplayName = "S-05 unit: at the partition bound further keys share one limiter per action (bounded memory)")]
    public void PartitionBound()
    {
        using var control = Control(limit: 2, window: TimeSpan.FromMinutes(5), maxPartitions: 2);
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "1", null)));
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "2", null)));

        // Keys 3..6 of action "a" share one overflow limiter; action "b" has its own.
        var overflow = Enumerable.Range(3, 4).Select(i => control.Decide(new DenialKey("a", i.ToString(System.Globalization.CultureInfo.InvariantCulture), null))).ToList();

        Assert.Equal(new[] { DenialDecision.Write, DenialDecision.Write, DenialDecision.WriteThrottled, DenialDecision.Suppress }, overflow);
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("b", "9", null)));
        Assert.Equal(2, control.PartitionCount);
    }

    [Fact(DisplayName = "S-05 unit: idle partitions are evicted at the bound, so new keys get their own partition again")]
    public async Task IdlePartitionsAreEvicted()
    {
        var window = TimeSpan.FromSeconds(2);
        using var control = Control(limit: 1, window: window, maxPartitions: 1);
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "1", null)));
        await Task.Delay(window + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        var phase2 = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "2", null)));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(new DenialKey("a", "2", null)));
        Assert.True(phase2.Elapsed < window, $"inconclusive: phase 2 took {phase2.Elapsed}, longer than the {window} window");
        Assert.Equal(1, control.PartitionCount);
    }

    [Fact(DisplayName = "S-05 unit: a single denial on a new key is written (targeted or not)")]
    public void SingleDenialOnANewKeyIsWritten()
    {
        using var control = Control(limit: 2, window: TimeSpan.FromMinutes(5), maxPartitions: 100);

        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-a", null)));

        // Whatever other names the same network tried before, one attempt on a new name is written.
        var network = new DenialKey("core.auth.login", "ip:10.0.0.0", null, Anonymous: true);
        for (var i = 0; i < 4; i++)
        {
            control.Decide(network with { Target = control.SubjectKey("OTHER-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)) });
        }

        Assert.Equal(DenialDecision.Write, control.Decide(network with { Target = control.SubjectKey("ONCE") }));
    }

    [Fact(DisplayName = "S-05 unit scan: a known and an unknown name from the same actor produce identical decision sequences")]
    public void KnownAndUnknownNamesAreIndistinguishable()
    {
        using var control = Control(limit: 2, window: TimeSpan.FromMinutes(5), maxPartitions: 100);
        var network = new DenialKey("core.auth.login", "ip:10.0.0.0", null, Anonymous: true);

        var known = Enumerable.Range(0, 5).Select(_ => control.Decide(network with { Target = control.SubjectKey("KNOWN@DEMO.ALIAS.EXAMPLE") })).ToList();
        var unknown = Enumerable.Range(0, 5).Select(_ => control.Decide(network with { Target = control.SubjectKey("UNKNOWN@DEMO.ALIAS.EXAMPLE") })).ToList();

        Assert.Equal(
            new[] { DenialDecision.Write, DenialDecision.Write, DenialDecision.WriteThrottled, DenialDecision.Suppress, DenialDecision.Suppress },
            known);
        Assert.Equal(known, unknown);
    }

    [Fact(DisplayName = "S-05 unit F-03 scan: subject keys are a per-process keyed hash (stable in one instance, different across instances, never the name)")]
    public void SubjectKeysAreKeyedHashes()
    {
        using var first = Control(limit: 2, window: TimeSpan.FromMinutes(5), maxPartitions: 100);
        using var second = Control(limit: 2, window: TimeSpan.FromMinutes(5), maxPartitions: 100);

        Assert.Equal(first.SubjectKey("USER@DEMO.ALIAS.EXAMPLE"), first.SubjectKey("USER@DEMO.ALIAS.EXAMPLE"));
        Assert.NotEqual(first.SubjectKey("USER@DEMO.ALIAS.EXAMPLE"), first.SubjectKey("OTHER@DEMO.ALIAS.EXAMPLE"));
        Assert.NotEqual(first.SubjectKey("USER@DEMO.ALIAS.EXAMPLE"), second.SubjectKey("USER@DEMO.ALIAS.EXAMPLE"));
        Assert.DoesNotContain("USER", first.SubjectKey("USER@DEMO.ALIAS.EXAMPLE"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "S-05 unit: at the per-actor cap a new key evicts the actor's least-recently-used key and its first denials are written")]
    public void PerActorCapEvictsTheLeastRecentlyUsedKey()
    {
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromMinutes(5),
            MaxPartitions = 100,
            MaxPartitionsPerActor = 2,
        }));
        // Keys of different actions without company or target: the per-actor LRU alone (no aggregate ceiling applies).
        var first = new DenialKey("a1", "user-a", null);
        var second = new DenialKey("a2", "user-a", null);
        var third = new DenialKey("a3", "user-a", null);
        Assert.Equal(DenialDecision.Write, control.Decide(first));
        Assert.Equal(DenialDecision.Write, control.Decide(second));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(first)); // first is now the most recently used

        // At the cap: the third key evicts the LRU key (second) and gets its own fresh partition.
        Assert.Equal(DenialDecision.Write, control.Decide(third));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(third));
        Assert.Equal(2, control.PartitionCount);

        // first kept its partition (still throttled); second, evicted, comes back with a fresh window (written).
        Assert.Equal(DenialDecision.Suppress, control.Decide(first));
        Assert.Equal(DenialDecision.Write, control.Decide(second));
        Assert.Equal(2, control.PartitionCount);

        // Another actor is not affected by user-a's evictions.
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a1", "user-b", null)));
    }

    [Fact(DisplayName = "S-05 unit: an actor rotating 3 x MaxPartitionsPerActor names, each PermitLimit + 1 times in one window, writes at most the aggregate limit + 1 rows; the first denial of each of the first MaxPartitionsPerActor names is written")]
    public void AggregateCeilingBoundsRotatingNames()
    {
        const int limit = 2;
        const int cap = 4;
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = limit,
            Window = TimeSpan.FromMinutes(5),
            MaxPartitions = 1_000,
            MaxPartitionsPerActor = cap,
        }));
        var network = new DenialKey("core.auth.login", "ip:10.0.0.0", null, Anonymous: true);
        var names = Enumerable.Range(0, 3 * cap).Select(i => control.SubjectKey("NAME-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
        var decisions = new List<(int Name, int Attempt, DenialDecision Decision)>();

        // Round robin: every name once, then every name again, PermitLimit + 1 rounds.
        for (var attempt = 0; attempt <= limit; attempt++)
        {
            for (var name = 0; name < names.Count; name++)
            {
                decisions.Add((name, attempt, control.Decide(network with { Target = names[name] })));
            }
        }

        var written = decisions.Count(d => d.Decision is DenialDecision.Write or DenialDecision.WriteThrottled);
        Assert.True(written <= (cap * limit) + 1, $"{written} rows written, aggregate limit {cap * limit} + 1");
        Assert.All(decisions.Where(d => d.Attempt == 0 && d.Name < cap), d => Assert.Equal(DenialDecision.Write, d.Decision));
        Assert.Single(decisions, d => d.Decision == DenialDecision.WriteThrottled);

        // Another actor has its own aggregate.
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("core.auth.login", "ip:10.0.1.0", null, names[0], Anonymous: true)));
    }

    [Fact(DisplayName = "S-05 unit: the suppressed count of an evicted partition is reported by the actor's aggregate throttled row")]
    public void EvictedSuppressedCountIsReportedByTheAggregate()
    {
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = 4,
            Window = TimeSpan.FromMinutes(5),
            MaxPartitions = 100,
            MaxPartitionsPerActor = 2,
        }));
        var network = new DenialKey("core.auth.login", "ip:10.0.0.0", null, Anonymous: true);
        DenialKey Name(int i) => network with { Target = "t" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) };

        // Aggregate limit 8, consumed by written rows only: t0 writes 4 (then its throttled row and 1 suppressed repeat).
        Assert.Equal(
            new[] { DenialDecision.Write, DenialDecision.Write, DenialDecision.Write, DenialDecision.Write, DenialDecision.WriteThrottled, DenialDecision.Suppress },
            Enumerable.Range(0, 6).Select(_ => control.Decide(Name(0))).ToArray());

        // t1..t4 write once each (8 written); t2 evicts t0 (LRU), whose unreported count moves to the aggregate.
        for (var i = 1; i <= 4; i++)
        {
            Assert.Equal(DenialDecision.Write, control.Decide(Name(i)));
        }

        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(Name(5), out var suppressed));
        Assert.Equal(1, suppressed);
        Assert.Equal(DenialDecision.Suppress, control.Decide(Name(6)));
    }

    [Fact(DisplayName = "S-05 unit: suppressed repeats on one key do not reduce the first-denial writes of the actor's other keys")]
    public void SuppressedRepeatsDoNotDrainTheAggregate()
    {
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = 2,
            Window = TimeSpan.FromMinutes(5),
            MaxPartitions = 100,
            MaxPartitionsPerActor = 4,
        }));
        var network = new DenialKey("core.auth.login", "ip:10.0.0.0", null, Anonymous: true);

        // One name hammered 20 times: 2 written, its throttled row, 17 suppressed (aggregate limit 8: 2 consumed).
        for (var i = 0; i < 20; i++)
        {
            control.Decide(network with { Target = "hammered" });
        }

        // Six other names: each first denial is written (2 + 6 = 8, the aggregate limit).
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(DenialDecision.Write, control.Decide(network with { Target = "other-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) }));
        }

        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(network with { Target = "one-too-many" }));
    }

    [Fact(DisplayName = "S-05 unit: aggregates are per company: the same actor's denials in company B are written after its aggregate for company A is spent")]
    public void AggregateIsPerCompany()
    {
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromMinutes(5),
            MaxPartitions = 100,
            MaxPartitionsPerActor = 2,
        }));
        var companyA = Guid.CreateVersion7();
        var companyB = Guid.CreateVersion7();
        var inA = new DenialKey("a", "user-a", companyA);

        // Aggregate limit 2 for (a, user-a, A): two targets written, the third throttled, the fourth suppressed.
        Assert.Equal(DenialDecision.Write, control.Decide(inA with { Target = "t1" }));
        Assert.Equal(DenialDecision.Write, control.Decide(inA with { Target = "t2" }));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(inA with { Target = "t3" }));
        Assert.Equal(DenialDecision.Suppress, control.Decide(inA with { Target = "t4" }));

        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-a", companyB, "t1")));
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-a", companyB, "t2")));
    }

    [Fact(DisplayName = "S-05 unit: after a window passes, an actor that was at its cap gets fresh partitions again")]
    public async Task ActorAtItsCapGetsFreshPartitionsAfterAWindow()
    {
        var window = TimeSpan.FromSeconds(2);
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = 1,
            Window = window,
            MaxPartitions = 100,
            MaxPartitionsPerActor = 2,
        }));
        // Different actions without company or target: the per-actor LRU alone (no aggregate ceiling applies).
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("b1", "user-a", null)));
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("b2", "user-a", null)));

        await Task.Delay(window + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        var phase2 = System.Diagnostics.Stopwatch.StartNew();
        var fresh = new[] { new DenialKey("b3", "user-a", null), new DenialKey("b4", "user-a", null) };
        Assert.Equal(DenialDecision.Write, control.Decide(fresh[0]));
        Assert.Equal(DenialDecision.Write, control.Decide(fresh[1]));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(fresh[0]));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(fresh[1]));
        Assert.True(phase2.Elapsed < window, $"inconclusive: phase 2 took {phase2.Elapsed}, longer than the {window} window");
        Assert.Equal(2, control.PartitionCount);
    }

    [Fact(DisplayName = "S-05 unit F-02: an anonymous flood that fills the anonymous pool and its overflow does not suppress an authenticated actor's first denials")]
    public void AnonymousFloodDoesNotPushUsersIntoOverflow()
    {
        var logger = new ListLogger();
        using var control = new DenialFloodControl(
            Options.Create(new DenialFloodControlOptions { PermitLimit = 2, Window = TimeSpan.FromMinutes(5), MaxPartitions = 2 }),
            logger);

        // Anonymous networks 1-2 fill the anonymous pool; 3-6 share its overflow limiter for action "a" and exhaust it.
        for (var i = 1; i <= 6; i++)
        {
            control.Decide(new DenialKey("a", "ip:10.0." + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".0", null, Anonymous: true));
        }

        Assert.Equal(DenialDecision.Suppress, control.Decide(new DenialKey("a", "ip:10.0.7.0", null, Anonymous: true)));
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-1", Guid.CreateVersion7())));
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-2", Guid.CreateVersion7())));

        // Each pool holds MaxPartitions keys: 2 anonymous networks and 2 users.
        Assert.Equal(4, control.PartitionCount);

        // Entering overflow mode is logged once per pool (EventId 4103), not once per suppressed key.
        var overflow = Assert.Single(logger.Entries, e => e.EventId.Id == 4103);
        Assert.Equal(LogLevel.Warning, overflow.Level);
        Assert.Contains("anonymous", overflow.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "S-05 unit P-01: with the aggregate store full of spent, still-hit aggregates, a new actor rotating targets shares the per-action overflow limiter (rows bounded) and the spent actors' partitions are not swept")]
    public async Task FullAggregateStoreSendsNewKeysToOverflow()
    {
        // QA repro (round 2 re-review, code L-A / security P-01 / QA S1). L-6: 2 s window with inconclusive guards.
        var window = TimeSpan.FromSeconds(2);
        var ct = TestContext.Current.CancellationToken;
        var logger = new ListLogger();
        using var control = new DenialFloodControl(
            Options.Create(new DenialFloodControlOptions
            {
                PermitLimit = 1,
                Window = window,
                MaxPartitions = 2,
                MaxPartitionsPerActor = 1,
            }),
            logger);
        var a = new DenialKey("core.auth.login", "ip:10.0.1.0", null, "target-a", Anonymous: true);
        var b = new DenialKey("core.auth.login", "ip:10.0.2.0", null, "target-b", Anonymous: true);

        // Aggregate limit 1 x 1: A's and B's first written denial spends their aggregate; the next one is its throttled row.
        var started = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(DenialDecision.Write, control.Decide(a));
        Assert.Equal(DenialDecision.Write, control.Decide(b));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(a));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(b));

        // Keep hitting both for (almost) a window: their aggregates stay alive and spent.
        while (started.Elapsed < window - TimeSpan.FromMilliseconds(300))
        {
            Assert.Equal(DenialDecision.Suppress, control.Decide(a));
            Assert.Equal(DenialDecision.Suppress, control.Decide(b));
            await Task.Delay(50, ct);
        }

        // Past the first window: A's and B's partitions were created a whole window ago; their aggregates were seen recently.
        var remaining = window + TimeSpan.FromMilliseconds(200) - started.Elapsed;
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, ct);
        }

        var c = new DenialKey("core.auth.login", "ip:10.0.3.0", null, Anonymous: true);
        var decisions = Enumerable.Range(0, 20)
            .Select(i => control.Decide(c with { Target = "target-c-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) }))
            .ToList();
        Assert.True(
            started.Elapsed < (2 * window) - TimeSpan.FromMilliseconds(400),
            $"inconclusive: C ran at {started.Elapsed}, after A's and B's aggregates could be idle for a {window} window");

        var written = decisions.Count(d => d is DenialDecision.Write or DenialDecision.WriteThrottled);
        Assert.True(written <= 2, $"{written} rows written for C, at most PermitLimit + 1 = 2 (one overflow limiter per action)");
        Assert.Equal(2, control.PartitionCount);
        Assert.Single(logger.Entries, e => e.EventId.Id == 4103);
    }

    [Fact(DisplayName = "S-05 unit N-1: the flood-control validation message names every constraint")]
    public void ValidationMessageNamesEveryConstraint()
    {
        foreach (var name in new[] { "PermitLimit", "Window", "MaxPartitions", "MaxPartitionsPerActor", "AnonymousIpv6PrefixLength" })
        {
            Assert.Contains(name, DenialFloodControlOptions.ValidationMessage, StringComparison.Ordinal);
        }

        Assert.False(new DenialFloodControlOptions { MaxPartitionsPerActor = 0 }.IsValid());
        Assert.False(new DenialFloodControlOptions { AnonymousIpv6PrefixLength = 129 }.IsValid());
        Assert.True(new DenialFloodControlOptions().IsValid());
    }

    [Theory(DisplayName = "AT-M1-18 unit R3-1: SET or ALTER SYSTEM on session_replication_role is a violation naming the parameter")]
    [InlineData("SET")]
    [InlineData("ALTER SYSTEM")]
    public void ReplicationRoleParameterPrivilegeIsAViolation(string privilege)
    {
        var snapshot = SafeSnapshot() with { ReplicationRoleParameterPrivileges = new[] { privilege } };

        var violation = Assert.Single(AppConnectionSafety.Violations(snapshot));

        Assert.Contains("session_replication_role", violation, StringComparison.Ordinal);
        Assert.Contains(privilege, violation, StringComparison.Ordinal);
        Assert.Empty(AppConnectionSafety.Violations(SafeSnapshot() with { ReplicationRoleParameterPrivileges = Array.Empty<string>() }));
    }

    [Theory(DisplayName = "AT-M1-18 unit R3-1 / N-1: the snapshot SQL checks the parameter privileges and excludes pg_* schemas with starts_with")]
    [InlineData("has_parameter_privilege(current_user, 'session_replication_role', p.privilege)")]
    [InlineData("('ALTER SYSTEM')")]
    [InlineData("NOT starts_with(n.nspname, 'pg_')")]
    public void SnapshotSqlFragments(string fragment)
    {
        Assert.Contains(fragment, AppConnectionSafety.SnapshotSql, StringComparison.Ordinal);
        Assert.DoesNotContain("NOT LIKE 'pg", AppConnectionSafety.SnapshotSql, StringComparison.Ordinal);
    }

    private static DenialFloodControl Control(int limit, TimeSpan window, int maxPartitions) =>
        new(Options.Create(new DenialFloodControlOptions { PermitLimit = limit, Window = window, MaxPartitions = maxPartitions }));

    /// <summary>Collects log entries (level, event id, formatted message).</summary>
    private sealed class ListLogger : ILogger<DenialFloodControl>
    {
        public List<(LogLevel Level, EventId EventId, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            Entries.Add((logLevel, eventId, formatter(state, exception)));
        }
    }

    private static AppConnectionSnapshot SafeSnapshot() => new(
        CurrentUser: "alias_app",
        SessionUser: "alias_app",
        IsSuperuser: false,
        BypassesRowSecurity: false,
        SessionReplicationRole: "origin",
        RowSecurity: "on",
        SearchPath: AppConnectionSafety.ExpectedSearchPath,
        PresetCustomSettings: Array.Empty<string>(),
        AuditTableExists: true,
        AuditModifyPrivileges: Array.Empty<string>(),
        OwnedObjectCount: 0);
}
