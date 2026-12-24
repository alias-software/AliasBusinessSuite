using System.Data.Common;
using System.Diagnostics;
using System.Text;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Alias.Core.AspNetCore.Audit;

/// <summary>
/// The audit service of a product host (contract on <see cref="IAuditWriter"/>, T04 brief item 1):
/// <list type="bullet">
/// <item>every row is written through a short-lived <see cref="CoreDbContext"/> (no host options: not guarded, nothing
/// else tracked) on the chosen connection, so no pending change of the caller's contexts is ever saved (review H-01);</item>
/// <item><see cref="AppendAsync(AuditEntry, CancellationToken)"/>: the scope's shared connection, inside the unit-of-work
/// transaction when one is open;</item>
/// <item><see cref="AppendAsync(AuditEntry, DbTransaction, CancellationToken)"/>: the given transaction and its connection;</item>
/// <item><see cref="AppendDenialAsync"/>: a new connection from the host's data source (own transaction), the
/// <see cref="AuditTimeouts.Denial"/> budget, and <see cref="DenialFloodControl"/> (company in the key only when it is the
/// request's validated active company, or when there is no HTTP request);</item>
/// <item>plain INSERT, never read back; UTC time from the DI <see cref="TimeProvider"/>; correlation id = W3C trace id of
/// the current activity; client IP truncated per <see cref="AuditClientIpOptions"/> (null for <c>system:*</c> actors or
/// without an HTTP request); <c>changes</c> redacted by <see cref="AuditChangesSerializer"/>.</item>
/// </list>
/// </summary>
internal sealed class CoreAuditWriter : IAuditWriter
{
    /// <summary>Written when a key's denial rows are suppressed for the rest of the window (T03 security S-05).</summary>
    public const string DenialsThrottledAction = "core.audit.denials_throttled";

    private const int ActorDisplayMax = 200;

    private const int ObjectIdMax = 100;

    private const int CorrelationIdMax = 100;

    private const string SystemActorPrefix = "system:";

    private static readonly Action<ILogger, string, Guid?, Guid?, Exception?> LogThrottled = LoggerMessage.Define<string, Guid?, Guid?>(
        LogLevel.Warning,
        new EventId(4101, "AuditDenialsThrottled"),
        "Denial audit rows for action {Action} are throttled for the rest of the window (actor {ActorId}, company {CompanyId}).");

    private readonly RequestUnitOfWork _unitOfWork;

    private readonly NpgsqlDataSource _dataSource;

    private readonly TimeProvider _time;

    private readonly IHttpContextAccessor _http;

    private readonly ILoggerFactory _loggerFactory;

    private readonly DenialFloodControl _floodControl;

    private readonly AuditClientIpOptions _clientIp;

    private readonly int _floodKeyIpv6Prefix;

    private readonly ICompanyContext _companyContext;

    private readonly ILogger<CoreAuditWriter> _logger;

    public CoreAuditWriter(
        RequestUnitOfWork unitOfWork,
        NpgsqlDataSource dataSource,
        TimeProvider time,
        IHttpContextAccessor http,
        ILoggerFactory loggerFactory,
        DenialFloodControl floodControl,
        IOptions<AuditClientIpOptions> clientIp,
        IOptions<DenialFloodControlOptions> floodControlOptions,
        ICompanyContext companyContext)
    {
        _floodKeyIpv6Prefix = floodControlOptions.Value.AnonymousIpv6PrefixLength;
        _companyContext = companyContext;
        _unitOfWork = unitOfWork;
        _dataSource = dataSource;
        _time = time;
        _http = http;
        _loggerFactory = loggerFactory;
        _floodControl = floodControl;
        _clientIp = clientIp.Value;
        _logger = loggerFactory.CreateLogger<CoreAuditWriter>();
    }

    public Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return InsertAsync(ToRow(entry), _unitOfWork.Connection, _unitOfWork.Transaction, cancellationToken);
    }

    public Task AppendAsync(AuditEntry entry, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(transaction);
        var connection = transaction.Connection
            ?? throw new ArgumentException("The transaction is no longer usable (it has no connection).", nameof(transaction));
        return InsertAsync(ToRow(entry), connection, transaction, cancellationToken);
    }

    public Task AppendDenialAsync(AuditEntry entry) => AppendDenialCoreAsync(entry, floodSubject: null);

    public Task AppendDenialAsync(AuditEntry entry, string floodSubject)
    {
        ArgumentNullException.ThrowIfNull(floodSubject);
        return AppendDenialCoreAsync(entry, floodSubject);
    }

    private async Task AppendDenialCoreAsync(AuditEntry entry, string? floodSubject)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Outcome is not (AuditOutcomes.Denied or AuditOutcomes.Failed))
        {
            throw new ArgumentException("AppendDenialAsync writes denied or failed outcomes only.", nameof(entry));
        }

        // Key: action, actor (user id; system actor name; otherwise the truncated client IP) and company. Within an HTTP
        // request the company is part of the key only when it is the validated active company: a company id the caller
        // sent but is not a member of (core.company.access_denied) is attacker-controlled and must not create new keys.
        // The row itself still records the attempted company.
        // Anonymous actors use their own partition pool, keyed on the client network (IPv6 /32, F-02). A failed login
        // passes the submitted name as its flood subject, hashed with a per-process key whether or not the account exists,
        // so known and unknown names get the same decisions (no enumeration). Each name has its own key: other names'
        // denials do not throttle it (F-03) until the actor's aggregate for the action and company is spent; then further
        // denials, first ones for new names included, are suppressed until the window renews and one throttled row with
        // the suppressed count summarises them. The per-actor LRU cap and the aggregate bound memory and rows.
        var anonymous = entry.ActorId is null && !IsSystemActor(entry);
        var actor = entry.ActorId?.ToString("N")
            ?? (anonymous ? "ip:" + (FloodKeyIp() ?? "-") : entry.ActorDisplay);
        var keyCompany = _http.HttpContext is null || entry.CompanyId == _companyContext.CompanyId ? entry.CompanyId : null;
        var target = floodSubject is null ? null : _floodControl.SubjectKey(floodSubject);
        AuditEvent row;
        switch (_floodControl.Decide(new DenialKey(entry.Action, actor, keyCompany, target, anonymous), out var suppressed))
        {
            case DenialDecision.Suppress:
                return;
            case DenialDecision.Write:
                row = ToRow(entry);
                break;
            default:
                LogThrottled(_logger, entry.Action, entry.ActorId, entry.CompanyId, null);
                row = ToRow(entry with
                {
                    Action = DenialsThrottledAction,
                    Outcome = AuditOutcomes.Denied,
                    ObjectType = null,
                    ObjectId = null,
                    Changes = null
                });
                row.Changes = AuditChangesSerializer.SerializeThrottled(entry.Action, suppressed);
                break;
        }

        using var timeout = AuditTimeouts.ForDenial();
        var connection = await _dataSource.OpenConnectionAsync(timeout.Token).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            await InsertAsync(row, connection, transaction: null, timeout.Token).ConfigureAwait(false);
        }
    }

    private AuditEvent ToRow(AuditEntry entry) => new()
    {
        Id = Guid.CreateVersion7(),
        OccurredAt = _time.GetUtcNow(),
        ActorId = entry.ActorId,
        ActorDisplay = Truncate(entry.ActorDisplay, ActorDisplayMax) ?? AuditActors.Anonymous,
        CompanyId = entry.CompanyId,
        Action = entry.Action,
        ObjectType = entry.ObjectType,
        ObjectId = Truncate(entry.ObjectId, ObjectIdMax),
        Outcome = entry.Outcome,
        CorrelationId = Truncate(entry.CorrelationId ?? CurrentTraceId(), CorrelationIdMax),
        ClientIp = IsSystemActor(entry) || !_clientIp.Store ? null : TruncatedRemoteIp(),
        Changes = AuditChangesSerializer.Serialize(entry.Changes),
    };

    private async Task InsertAsync(AuditEvent row, DbConnection connection, DbTransaction? transaction, CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>();
        CoreDbContext.ConfigureNpgsql(options, connection);

        // Not built by DI: hand it the host's logger factory so EF diagnostics reach the app logs.
        options.UseLoggerFactory(_loggerFactory);
        var audit = new CoreDbContext(options.Options);
        await using (audit.ConfigureAwait(false))
        {
            if (transaction is not null)
            {
                await audit.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
            }

            audit.AuditEvents.Add(row);
            await audit.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsSystemActor(AuditEntry entry) =>
        entry.ActorId is null && entry.ActorDisplay.StartsWith(SystemActorPrefix, StringComparison.Ordinal);

    private string? TruncatedRemoteIp() =>
        ClientIpTruncation.Truncate(_http.HttpContext?.Connection.RemoteIpAddress, _clientIp.Ipv4PrefixLength, _clientIp.Ipv6PrefixLength);

    /// <summary>The client network of an anonymous flood-control key (IPv4 as stored, IPv6 at the wider key prefix).</summary>
    private string? FloodKeyIp() =>
        ClientIpTruncation.Truncate(_http.HttpContext?.Connection.RemoteIpAddress, _clientIp.Ipv4PrefixLength, _floodKeyIpv6Prefix);

    private static string? CurrentTraceId() =>
        Activity.Current is { } activity && activity.TraceId != default ? activity.TraceId.ToHexString() : null;

    /// <summary>
    /// At most <paramref name="max"/> characters as PostgreSQL counts them (Unicode scalar values, <c>varchar(n)</c>), cut on a
    /// character boundary so a surrogate pair is never split (security review round 2 F-13); U+0000 (refused by
    /// <c>text</c>) and unpaired surrogates (not encodable) become U+FFFD.
    /// </summary>
    internal static string? Truncate(string? value, int max)
    {
        if (value is null)
        {
            return null;
        }

        var builder = new StringBuilder(Math.Min(value.Length, max * 2));
        var count = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (count == max)
            {
                break;
            }

            builder.Append(rune.Value == 0 ? Rune.ReplacementChar : rune);
            count++;
        }

        return builder.ToString();
    }
}
