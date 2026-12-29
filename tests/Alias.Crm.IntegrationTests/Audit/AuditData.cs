using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Alias.Core.AspNetCore.Security;
using Alias.Crm.Accounts;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Crm.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Alias.Crm.IntegrationTests.Audit;

/// <summary>One row of <c>core.audit_events</c>, read on the administrator connection (the runtime role cannot SELECT it).</summary>
internal sealed record AuditRow(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid? ActorId,
    string ActorDisplay,
    Guid? CompanyId,
    string Action,
    string? ObjectType,
    string? ObjectId,
    string Outcome,
    string? CorrelationId,
    string? ClientIp,
    string? Changes);

/// <summary>Audit rows and synthetic T04 data. SQL text is always a literal; values are parameters.</summary>
internal static class AuditData
{
    /// <summary>Action of audit events seeded directly by the tests (never written by the product).</summary>
    public const string SeededAction = "t04.test.seeded";

    /// <summary>Fixed instant for synthetic timestamps that are not asserted.</summary>
    public static readonly DateTimeOffset SyntheticNow = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Rows matching every non-null filter, ordered by <c>occurred_at, id</c>.</summary>
    public static async Task<List<AuditRow>> RowsAsync(
        string admin,
        string? action = null,
        Guid? actorId = null,
        Guid? companyId = null,
        string? objectId = null,
        string? outcome = null,
        string? clientIp = null)
    {
        await using var connection = new Npgsql.NpgsqlConnection(admin);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new Npgsql.NpgsqlCommand(
            """
            SELECT id, occurred_at, actor_id, actor_display, company_id, action, object_type, object_id, outcome,
                   correlation_id, client_ip, changes::text
            FROM core.audit_events
            WHERE (@action::text IS NULL OR action = @action::text)
              AND (@actor::uuid IS NULL OR actor_id = @actor::uuid)
              AND (@company::uuid IS NULL OR company_id = @company::uuid)
              AND (@object::text IS NULL OR object_id = @object::text)
              AND (@outcome::text IS NULL OR outcome = @outcome::text)
              AND (@ip::text IS NULL OR client_ip = @ip::text)
            ORDER BY occurred_at, id
            """,
            connection);
        command.Parameters.AddWithValue("action", (object?)action ?? DBNull.Value);
        command.Parameters.AddWithValue("actor", (object?)actorId ?? DBNull.Value);
        command.Parameters.AddWithValue("company", (object?)companyId ?? DBNull.Value);
        command.Parameters.AddWithValue("object", (object?)objectId ?? DBNull.Value);
        command.Parameters.AddWithValue("outcome", (object?)outcome ?? DBNull.Value);
        command.Parameters.AddWithValue("ip", (object?)clientIp ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<AuditRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(new AuditRow(
                reader.GetGuid(0),
                reader.GetFieldValue<DateTimeOffset>(1),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetGuid(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10),
                reader.IsDBNull(11) ? null : reader.GetString(11)));
        }

        return rows;
    }

    /// <summary>Company of each given audit row id (administrator connection).</summary>
    public static async Task<Dictionary<Guid, Guid?>> CompaniesOfAsync(string admin, IReadOnlyCollection<Guid> ids)
    {
        await using var connection = new Npgsql.NpgsqlConnection(admin);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT id, company_id FROM core.audit_events WHERE id = ANY(@ids)",
            connection);
        command.Parameters.AddWithValue("ids", ids.ToArray());
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var result = new Dictionary<Guid, Guid?>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            result[reader.GetGuid(0)] = reader.IsDBNull(1) ? null : reader.GetGuid(1);
        }

        return result;
    }

    /// <summary>Inserts one audit event as the runtime role (INSERT is its only audit privilege).</summary>
    public static async Task<Guid> AuditEventAsync(
        string app,
        Guid? companyId,
        string objectId,
        DateTimeOffset occurredAt,
        Guid? id = null,
        string? changesJson = null,
        string? clientIp = null)
    {
        var eventId = id ?? Guid.CreateVersion7();
        await Sql.ExecAsync(
            app,
            """
            INSERT INTO core.audit_events (id, occurred_at, actor_id, actor_display, company_id, action, object_type, object_id,
                outcome, correlation_id, client_ip, changes)
            VALUES (@id, @at, NULL, 'system:t04-test', @company, 't04.test.seeded', 'test', @object, 'success',
                '0af7651916cd43dd8448eb211c80319c', @ip, @changes::jsonb)
            """,
            ("id", eventId),
            ("at", occurredAt),
            ("company", companyId),
            ("object", objectId),
            ("ip", clientIp),
            ("changes", changesJson));
        return eventId;
    }

    /// <summary>A synthetic CRM account (not saved).</summary>
    public static Account NewAccount(Guid companyId, Guid? id = null, string name = "Compte T04 (synthétique)") => new()
    {
        Id = id ?? Guid.CreateVersion7(),
        CompanyId = companyId,
        Name = name,
        Source = AccountSource.Manual,
        CountryCode = "MA",
        CreatedAt = SyntheticNow,
        UpdatedAt = SyntheticNow,
    };

    /// <summary>Hands <paramref name="stub"/> to <paramref name="db"/> the way <paramref name="write"/> names (not saved).</summary>
    public static void ApplyStubWrite(CrmDbContext db, Account stub, StubWrite write)
    {
        switch (write)
        {
            case StubWrite.Update:
                db.Accounts.Update(stub);
                break;
            case StubWrite.Remove:
                db.Accounts.Remove(stub);
                break;
            case StubWrite.AttachThenSet:
                db.Accounts.Attach(stub);
                stub.Name = stub.Name + " (attaché puis modifié)";
                break;
            case StubWrite.EntryModified:
                db.Entry(stub).State = EntityState.Modified;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(write), write, null);
        }
    }

    public static Task<string?> AccountNameAsync(string app, Guid accountId) =>
        Sql.ScalarAsync<string>(app, "SELECT name FROM crm.accounts WHERE id = @id", ("id", accountId));

    public static async Task<long> AccountCountAsync(string app, Guid accountId) =>
        await Sql.ScalarAsync<long>(app, "SELECT count(*) FROM crm.accounts WHERE id = @id", ("id", accountId));

    /// <summary>An idempotency record (company-owned, Core) for the given principal; inserted as the runtime role.</summary>
    public static async Task<Guid> IdempotencyRecordAsync(string app, Guid companyId, Guid principalId)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            app,
            """
            INSERT INTO core.idempotency_records (id, company_id, principal_id, operation, key, request_fingerprint, created_at,
                expires_at)
            VALUES (@id, @company, @principal, 't04.test', @key, @fingerprint, now(), now() + interval '1 day')
            """,
            ("id", id),
            ("company", companyId),
            ("principal", principalId),
            ("key", "key-" + id.ToString("N")),
            ("fingerprint", new byte[32]));
        return id;
    }

    /// <summary>A DI scope of the host whose company context is set to <paramref name="companyId"/> (null = no scope).</summary>
    public static IServiceScope Scope(CrmHost host, Guid? companyId)
    {
        ArgumentNullException.ThrowIfNull(host);
        var scope = host.Services.CreateScope();
        if (companyId is { } company)
        {
            scope.ServiceProvider.GetRequiredService<CompanyContext>().Activate(company, Array.Empty<string>());
        }

        return scope;
    }

    /// <summary>A W3C <c>traceparent</c> header value and its trace id (fresh per call).</summary>
    public static (string TraceParent, string TraceId) NewTraceParent()
    {
        var traceId = ActivityTraceId.CreateRandom().ToHexString();
        var spanId = ActivitySpanId.CreateRandom().ToHexString();
        return ($"00-{traceId}-{spanId}-01", traceId);
    }

    public static JsonElement ParseObject(string? json)
    {
        Assert.NotNull(json);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
        return document.RootElement.Clone();
    }
}

/// <summary>An HTTP client of the host with a chosen remote IP and no cookie handling (client-IP and anonymous-key tests).</summary>
internal static class IpClient
{
    public static HttpClient For(CrmHost host, IPAddress remoteIp)
    {
        ArgumentNullException.ThrowIfNull(host);
        var handler = host.Server.CreateHandler(context => context.Connection.RemoteIpAddress = remoteIp);
        return new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
    }

    public static async Task<HttpResponseMessage> LoginAsync(
        HttpClient http,
        string userName,
        string password,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(AuthContract.Login, UriKind.Relative))
        {
            Content = new StringContent(JsonSerializer.Serialize(new { userName, password }), Encoding.UTF8, "application/json"),
        };
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return await http.SendAsync(request, TestContext.Current.CancellationToken);
    }
}

/// <summary>
/// Records the SQL commands EF Core is about to send for the contexts accepted by a filter (EF's
/// <c>CommandExecuting</c> diagnostic event, which carries the context instance), so a test can prove that a refused
/// <c>SaveChanges</c> sent nothing. Subscribes to the process-wide EF diagnostic listener; parallel tests are told apart by
/// the context instance.
/// </summary>
internal sealed class SqlCommandRecorder : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private static readonly string CommandExecuting = RelationalEventId.CommandExecuting.Name!;

    private readonly Func<DbContext?, bool> _accept;

    private readonly ConcurrentQueue<string> _commands = new();

    private readonly List<IDisposable> _subscriptions = new();

    private readonly IDisposable _all;

    public SqlCommandRecorder(Func<DbContext?, bool> accept)
    {
        _accept = accept;
        _all = DiagnosticListener.AllListeners.Subscribe(this);
    }

    public IReadOnlyList<string> Commands => _commands.ToArray();

    public void OnNext(DiagnosticListener value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Name == DbLoggerCategory.Name)
        {
            lock (_subscriptions)
            {
                _subscriptions.Add(value.Subscribe(this, name => name == CommandExecuting));
            }
        }
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Key == CommandExecuting && value.Value is CommandEventData data && _accept(data.Context))
        {
            _commands.Enqueue(data.Command.CommandText);
        }
    }

    public void OnCompleted()
    {
    }

    public void OnError(Exception error)
    {
    }

    public void Dispose()
    {
        _all.Dispose();
        lock (_subscriptions)
        {
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }

            _subscriptions.Clear();
        }
    }
}

/// <summary>How a stub entity is handed to the context (security review round 2 F-01, round 3 P-04).</summary>
public enum StubWrite
{
    /// <summary><c>DbSet.Update(stub)</c>: every property modified.</summary>
    Update,

    /// <summary><c>DbSet.Remove(stub)</c>.</summary>
    Remove,

    /// <summary><c>DbSet.Attach(stub)</c> (unchanged), then a property set: detected as modified at SaveChanges.</summary>
    AttachThenSet,

    /// <summary><c>Entry(stub).State = EntityState.Modified</c>.</summary>
    EntryModified,
}

/// <summary>
/// A test-only endpoint that runs through the host's full pipeline (exception handler, authentication, company context,
/// authorization with <c>crm.accounts.read</c>, antiforgery): it attaches a <i>foreign</i> account, constructed with the
/// target's id and company, with <c>Update</c>, <c>Remove</c>, <c>Attach</c> and a property set, or
/// <c>Entry().State = Modified</c> (<see cref="StubWrite"/>) on the request's <see cref="CrmDbContext"/> and saves —
/// the cross-company write a buggy service would attempt (AT-M1-16). The endpoint is pre-selected before routing (the
/// routing middleware skips matching when an endpoint is already set), so it is not part of the host's endpoint table.
/// It is a route endpoint with the pattern <see cref="RoutePattern"/>, so any path below <see cref="Path"/> reaches it
/// (a test can put a marker in the path and check that logs carry the pattern, not the path; F-11).
/// </summary>
internal sealed class ForeignWriteProbe : IStartupFilter
{
    public const string Path = "/api/v1/t04-probe/foreign-write";

    public const string RoutePattern = Path + "/{**rest}";

    private static readonly string[] PostOnly = { "POST" };

    private readonly Guid _targetAccountId;

    private readonly Guid _targetCompanyId;

    private readonly StubWrite _write;

    public ForeignWriteProbe(Guid targetAccountId, Guid targetCompanyId, bool remove)
        : this(targetAccountId, targetCompanyId, remove ? StubWrite.Remove : StubWrite.Update)
    {
    }

    public ForeignWriteProbe(Guid targetAccountId, Guid targetCompanyId, StubWrite write)
    {
        _targetAccountId = targetAccountId;
        _targetCompanyId = targetCompanyId;
        _write = write;
    }

    /// <summary>The request contexts the probe used (to filter <see cref="SqlCommandRecorder"/>).</summary>
    public ConcurrentBag<DbContext> Contexts { get; } = new();

    public bool Reached { get; private set; }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        var endpoint = new RouteEndpoint(
            HandleAsync,
            RoutePatternFactory.Parse(RoutePattern),
            0,
            new EndpointMetadataCollection(new AuthorizeAttribute("crm.accounts.read"), new HttpMethodMetadata(PostOnly)),
            "T04 foreign-write probe");
        app.Use((context, nextMiddleware) =>
        {
            if (context.Request.Path.StartsWithSegments(Path, StringComparison.OrdinalIgnoreCase))
            {
                context.SetEndpoint(endpoint);
            }

            return nextMiddleware(context);
        });
        next(app);
    };

    private async Task HandleAsync(HttpContext http)
    {
        Reached = true;
        var db = http.RequestServices.GetRequiredService<CrmDbContext>();
        Contexts.Add(db);
        var foreign = AuditData.NewAccount(_targetCompanyId, _targetAccountId, "Modifié par une autre société");
        AuditData.ApplyStubWrite(db, foreign, _write);
        await db.SaveChangesAsync(http.RequestAborted);
        http.Response.StatusCode = StatusCodes.Status204NoContent;
    }
}
