using System.Net;
using Alias.Core.AspNetCore.Audit;
using Alias.Core.AspNetCore.Hosting;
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

    [Fact(DisplayName = "S-05 unit: after the window the key writes again and reports its next throttling once more")]
    public async Task WindowRenews()
    {
        var window = TimeSpan.FromMilliseconds(300);
        using var control = Control(limit: 1, window: window, maxPartitions: 100);
        var key = new DenialKey("t04.unit", "user-a", null);

        Assert.Equal(DenialDecision.Write, control.Decide(key));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(key));
        await Task.Delay(window + TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);

        Assert.Equal(DenialDecision.Write, control.Decide(key));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(key));
        Assert.Equal(DenialDecision.Suppress, control.Decide(key));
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
        var window = TimeSpan.FromMilliseconds(200);
        using var control = Control(limit: 1, window: window, maxPartitions: 1);
        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "1", null)));
        await Task.Delay(window + TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);

        Assert.Equal(DenialDecision.Write, control.Decide(new DenialKey("a", "2", null)));
        Assert.Equal(DenialDecision.WriteThrottled, control.Decide(new DenialKey("a", "2", null)));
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
