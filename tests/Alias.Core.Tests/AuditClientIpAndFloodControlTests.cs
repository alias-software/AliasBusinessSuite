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

    [Fact(DisplayName = "S-05 unit: one actor holds at most MaxPartitionsPerActor partitions; its further keys share one limiter per action without company")]
    public void PerActorPartitionCap()
    {
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = 2,
            Window = TimeSpan.FromMinutes(5),
            MaxPartitions = 100,
            MaxPartitionsPerActor = 3,
        }));

        // Three companies get their own partition (one write each).
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "attacker", Guid.CreateVersion7())));
        }

        // Every further company of the same actor and action shares one capped limiter.
        var collapsed = Enumerable.Range(0, 5).Select(_ => control.Decide(new DenialKey("a", "attacker", Guid.CreateVersion7()))).ToList();

        Assert.Equal(
            new[] { DenialDecision.Write, DenialDecision.Write, DenialDecision.WriteThrottled, DenialDecision.Suppress, DenialDecision.Suppress },
            collapsed);
        Assert.Equal(4, control.PartitionCount);
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "someone-else", Guid.CreateVersion7())));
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

    [Fact(DisplayName = "S-05 unit F-03: once the network key is spent, a submitted name is audited from its second attempt in the window; distinct junk names are not")]
    public void RepeatedNameGetsASecondChance()
    {
        using var control = Control(limit: 2, window: TimeSpan.FromMinutes(5), maxPartitions: 100);
        var network = new DenialKey("core.auth.login", "ip:10.0.0.0", null, Anonymous: true);
        var victim = control.SubjectKey("VICTIM@DEMO.ALIAS.EXAMPLE");

        // The network's own budget first, whatever the name: 2 writes, the throttled row, then suppression.
        Assert.Equal(DenialDecision.Write, control.Decide(network with { Target = control.SubjectKey("JUNK-1") }));
        Assert.Equal(DenialDecision.Write, control.Decide(network with { Target = control.SubjectKey("JUNK-2") }));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(network with { Target = control.SubjectKey("JUNK-3") }));
        Assert.Equal(DenialDecision.Suppress, control.Decide(network with { Target = control.SubjectKey("JUNK-4") }));

        // A repeated name: its first attempt is a sighting, the next ones are written up to the limit.
        var sequence = Enumerable.Range(0, 5).Select(_ => control.Decide(network with { Target = victim })).ToList();

        Assert.Equal(
            new[] { DenialDecision.Suppress, DenialDecision.Write, DenialDecision.Write, DenialDecision.Suppress, DenialDecision.Suppress },
            sequence);
    }

    [Fact(DisplayName = "S-05 unit F-03 scan: two names (one known, one unknown to the caller) get identical decision sequences from the same actor")]
    public void KnownAndUnknownNamesAreIndistinguishable()
    {
        using var control = Control(limit: 2, window: TimeSpan.FromMinutes(5), maxPartitions: 100);
        var network = new DenialKey("core.auth.login", "ip:10.0.0.0", null, Anonymous: true);
        for (var i = 0; i < 4; i++)
        {
            control.Decide(network with { Target = control.SubjectKey("JUNK-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)) });
        }

        var known = Enumerable.Range(0, 4).Select(_ => control.Decide(network with { Target = control.SubjectKey("KNOWN@DEMO.ALIAS.EXAMPLE") })).ToList();
        var unknown = Enumerable.Range(0, 4).Select(_ => control.Decide(network with { Target = control.SubjectKey("UNKNOWN@DEMO.ALIAS.EXAMPLE") })).ToList();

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

    [Fact(DisplayName = "S-05 unit F-03 scan: over the per-actor cap, targeted keys share a constant other-target key, separate from the network key")]
    public void OverCapTargetsShareAnOtherTargetKey()
    {
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = 2,
            Window = TimeSpan.FromMinutes(5),
            MaxPartitions = 100,
            MaxPartitionsPerActor = 3,
        }));
        var network = new DenialKey("core.auth.login", "ip:10.0.0.0", null, Anonymous: true);
        for (var i = 0; i < 3; i++)
        {
            control.Decide(network with { Target = control.SubjectKey("JUNK-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)) });
        }

        // Network key + 2 name keys = the cap of 3; every further name shares one other-target key with a fresh budget.
        control.Decide(network with { Target = control.SubjectKey("JUNK-A") });
        control.Decide(network with { Target = control.SubjectKey("JUNK-B") });
        Assert.Equal(3, control.PartitionCount);
        var other = Enumerable.Range(0, 3).Select(i => control.Decide(network with { Target = control.SubjectKey("NAME-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)) })).ToList();

        Assert.Equal(new[] { DenialDecision.Suppress, DenialDecision.Write, DenialDecision.Write }, other);
        Assert.Equal(4, control.PartitionCount);
    }

    [Fact(DisplayName = "S-05 unit scan: an actor's idle partitions are swept when it reaches its cap, so after a window a new company gets its own partition again")]
    public async Task ActorCapCountsLivePartitionsOnly()
    {
        var window = TimeSpan.FromSeconds(2);
        using var control = new DenialFloodControl(Options.Create(new DenialFloodControlOptions
        {
            PermitLimit = 1,
            Window = window,
            MaxPartitions = 100,
            MaxPartitionsPerActor = 2,
        }));
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-a", Guid.CreateVersion7())));
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-a", Guid.CreateVersion7())));

        await Task.Delay(window + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        // Both old partitions are idle for a whole window: two new companies get their own partitions (one write each).
        var phase2 = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-a", Guid.CreateVersion7())));
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "user-a", Guid.CreateVersion7())));
        Assert.True(phase2.Elapsed < window, $"inconclusive: phase 2 took {phase2.Elapsed}, longer than the {window} window");
        Assert.Equal(2, control.PartitionCount);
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
