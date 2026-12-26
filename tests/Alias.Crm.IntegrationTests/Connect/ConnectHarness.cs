using System.Collections.Concurrent;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using Alias.Connect.Abstractions;
using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Adapters.Mock;
using Alias.Connect.Runtime;
using Alias.Connect.Runtime.Persistence;
using Alias.Core.AspNetCore.Audit;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Crm.Connect;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Alias.Crm.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>
/// Wires the real Connect runtime and the real CRM upsert port to the shared PostgreSQL 18 container (as
/// <c>alias_app</c>), with the in-process mock ERP, a per-test company and connection, a credential known only to the
/// test (in-memory <c>test:</c> scheme), a capturing logger and a controllable clock.
/// </summary>
internal sealed class ConnectHarness : IAsyncDisposable
{
    public const string CredentialReference = "test:mock-erp";

    private readonly NpgsqlDataSource _dataSource;

    private ConnectHarness(PostgresFixture db, string database, Guid companyId)
    {
        Db = db;
        Database = database;
        CompanyId = companyId;
        // Base64 of random bytes: contains '+', '/' or '=' often enough that URL-encoded forms differ from the raw value.
        Credential = "mock-" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        Erp = MockErp.SyntheticV1();
        Erp.ExpectedCredential = Credential;
        _dataSource = NpgsqlDataSource.Create(db.App(database));
        Audit = new RecordingAuditPort(new CoreAuditWriter(
            new RequestUnitOfWork(_dataSource),
            _dataSource,
            Clock,
            new HttpContextAccessor(),
            NullLoggerFactory.Instance,
            new DenialFloodControl(Microsoft.Extensions.Options.Options.Create(new DenialFloodControlOptions())),
            Microsoft.Extensions.Options.Options.Create(new AuditClientIpOptions()),
            Microsoft.Extensions.Options.Options.Create(new DenialFloodControlOptions()),
            new CompanyContext()));
    }

    public PostgresFixture Db { get; }

    /// <summary>The database of the container this harness uses (the shared one unless a test provisions its own).</summary>
    public string Database { get; }

    public Guid CompanyId { get; }

    public string Credential { get; }

    public MockErp Erp { get; }

    public ManualClock Clock { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    public RecordingAuditPort Audit { get; }

    public ConnectRuntimeOptions Options { get; } = new()
    {
        PageSize = 5,
        CallTimeout = TimeSpan.FromSeconds(5),
        BaseBackoff = TimeSpan.FromMilliseconds(5),
        MaxBackoff = TimeSpan.FromMilliseconds(50),
        LeaseDuration = TimeSpan.FromMinutes(1),
    };

    /// <summary>Overrides the credential the resolver hands out (to simulate a wrong credential).</summary>
    public string? ResolvedCredentialOverride { get; set; }

    public static async Task<ConnectHarness> CreateAsync(PostgresFixture db, string database = PostgresFixture.Database) =>
        new(db, database, await TestData.CompanyAsync(db.App(database)));

    public SyncRunner Runner()
    {
        var credentials = CredentialResolver.FromEnvironment()
            .WithScheme("test", name => name == "mock-erp" ? ResolvedCredentialOverride ?? Credential : null);
        var adapters = new IErpAdapter[] { new MockErpAdapter(Erp) };
        var company = new CompanyContext();
        company.Activate(CompanyId, Array.Empty<string>());
        var scope = new RequestCompanyScope(company, new HttpContextAccessor());
        return new SyncRunner(
            _dataSource,
            new CompanyScopedDbContextFactory<ConnectDbContext>(scope),
            adapters,
            credentials,
            new CrmAccountUpsertPort(new CompanyScopedDbContextFactory<CrmDbContext>(scope), Audit, Clock),
            Options,
            Clock,
            Logs.CreateLogger<SyncRunner>());
    }

    public Task<SyncRunResult> RunAsync(Guid connectionId, CancellationToken? cancellationToken = null) =>
        Runner().RunAsync(
            new SyncRunRequest(CompanyId, connectionId, ConnectObjectTypes.Customers, TriggeredBy: null),
            cancellationToken ?? TestContext.Current.CancellationToken);

    public async Task<SyncRunSnapshot> RunToEndAsync(Guid connectionId) =>
        Assert.IsType<SyncRunFinished>(await RunAsync(connectionId)).Run;

    public async Task<Guid> ConnectionAsync(string? settings = null, bool enabled = true, Guid? companyId = null)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            Db.App(Database),
            """
            INSERT INTO connect.connections
                (id, company_id, adapter_type, adapter_profile, display_name, settings, secret_reference, is_enabled, created_at, updated_at)
            VALUES (@id, @company, 'mock', 'mock-v1', 'ERP fictif (test)', @settings::jsonb, @reference, @enabled, now(), now())
            """,
            ("id", id),
            ("company", companyId ?? CompanyId),
            ("settings", settings ?? """{"fixture":"synthetic-customers-v1"}"""),
            ("reference", CredentialReference),
            ("enabled", enabled));
        return id;
    }

    public async Task<long> AccountCountAsync() =>
        await Sql.ScalarAsync<long>(Db.App(Database), "SELECT count(*) FROM crm.accounts WHERE company_id = @c", ("c", CompanyId));

    public async Task<long> LinkCountAsync(Guid connectionId) =>
        await Sql.ScalarAsync<long>(
            Db.App(Database),
            "SELECT count(*) FROM connect.external_links WHERE company_id = @c AND connection_id = @k",
            ("c", CompanyId),
            ("k", connectionId));

    public async Task<Guid> LinkedAccountAsync(Guid connectionId, string externalId) =>
        await Sql.ScalarAsync<Guid>(
            Db.App(Database),
            """
            SELECT alias_object_id FROM connect.external_links
            WHERE company_id = @c AND connection_id = @k AND object_type = 'customers' AND external_id = @e
            """,
            ("c", CompanyId),
            ("k", connectionId),
            ("e", externalId));

    public async Task<string?> AccountFieldAsync(Guid accountId, string column) =>
        column switch
        {
            "name" => await Sql.ScalarAsync<string>(Db.App(Database), "SELECT name FROM crm.accounts WHERE id = @id", ("id", accountId)),
            "email" => await Sql.ScalarAsync<string>(Db.App(Database), "SELECT email FROM crm.accounts WHERE id = @id", ("id", accountId)),
            "city" => await Sql.ScalarAsync<string>(Db.App(Database), "SELECT city FROM crm.accounts WHERE id = @id", ("id", accountId)),
            "source" => await Sql.ScalarAsync<string>(Db.App(Database), "SELECT source FROM crm.accounts WHERE id = @id", ("id", accountId)),
            "code" => await Sql.ScalarAsync<string>(Db.App(Database), "SELECT code FROM crm.accounts WHERE id = @id", ("id", accountId)),
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };

    public async Task<string?> WatermarkAsync(Guid connectionId) =>
        await Sql.ScalarAsync<string>(
            Db.App(Database),
            "SELECT change_marker FROM connect.sync_watermarks WHERE company_id = @c AND connection_id = @k AND object_type = 'customers'",
            ("c", CompanyId),
            ("k", connectionId));

    /// <summary>Audit events of this company, read as the audit reader (the app role may only insert).</summary>
    public async Task<List<AuditRow>> AuditEventsAsync()
    {
        await using var connection = new NpgsqlConnection(Db.AuditReader(Database));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT actor_display, actor_id, action, object_type, object_id, outcome, correlation_id, changes::text
            FROM core.audit_events WHERE company_id = @c ORDER BY occurred_at, id
            """,
            connection);
        command.Parameters.AddWithValue("c", CompanyId);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<AuditRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(new AuditRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetGuid(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.IsDBNull(7) ? null : JsonDocument.Parse(reader.GetString(7))));
        }

        return rows;
    }

    /// <summary>Every row this company owns in the given tables, as JSON text (for "never contains the credential" checks).</summary>
    public async Task<string> DumpCompanyRowsAsync()
    {
        var dump = new List<string>();
        dump.AddRange(await Sql.ColumnAsync(Db.Admin(Database), "SELECT row_to_json(r)::text FROM connect.sync_runs r WHERE company_id = @c", ("c", CompanyId)));
        dump.AddRange(await Sql.ColumnAsync(Db.Admin(Database), "SELECT row_to_json(r)::text FROM connect.dead_letters r WHERE company_id = @c", ("c", CompanyId)));
        dump.AddRange(await Sql.ColumnAsync(Db.Admin(Database), "SELECT row_to_json(r)::text FROM connect.external_links r WHERE company_id = @c", ("c", CompanyId)));
        dump.AddRange(await Sql.ColumnAsync(Db.Admin(Database), "SELECT row_to_json(r)::text FROM connect.sync_watermarks r WHERE company_id = @c", ("c", CompanyId)));
        dump.AddRange(await Sql.ColumnAsync(Db.Admin(Database), "SELECT row_to_json(r)::text FROM connect.connections r WHERE company_id = @c", ("c", CompanyId)));
        dump.AddRange(await Sql.ColumnAsync(Db.Admin(Database), "SELECT row_to_json(r)::text FROM crm.accounts r WHERE company_id = @c", ("c", CompanyId)));
        dump.AddRange(await Sql.ColumnAsync(Db.Admin(Database), "SELECT row_to_json(r)::text FROM core.audit_events r WHERE company_id = @c", ("c", CompanyId)));
        return string.Join('\n', dump);
    }

    public async Task<List<DeadLetterRow>> DeadLettersAsync()
    {
        await using var connection = new NpgsqlConnection(Db.App(Database));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT d.connection_id, d.sync_run_id, r.connection_id, d.external_id, d.reason, d.payload::text
            FROM connect.dead_letters d JOIN connect.sync_runs r ON r.company_id = d.company_id AND r.id = d.sync_run_id
            WHERE d.company_id = @c ORDER BY d.created_at, d.id
            """,
            connection);
        command.Parameters.AddWithValue("c", CompanyId);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<DeadLetterRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(new DeadLetterRow(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetGuid(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        return rows;
    }

    public async ValueTask DisposeAsync()
    {
        await _dataSource.DisposeAsync();
        Logs.Dispose();
    }
}

internal sealed record AuditRow(
    string Actor,
    Guid? ActorId,
    string Action,
    string ObjectType,
    string ObjectId,
    string Outcome,
    string CorrelationId,
    JsonDocument? Changes);

internal sealed record DeadLetterRow(Guid ConnectionId, Guid SyncRunId, Guid RunConnectionId, string? ExternalId, string Reason, string? Payload);

/// <summary>A clock that follows real time but can be moved forward (lease expiry without sleeping).</summary>
internal sealed class ManualClock : TimeProvider
{
    private long _offsetTicks;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));

    public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);
}

/// <summary>
/// Fault injection around the audit port of the runtime tests. Rows are written by the real T04 audit writer on the caller's
/// transaction: through the production Connect audit port (<see cref="T06bContract.AuditPortType"/>) once it exists, until
/// then through a minimal test adapter with the same mapping. Can be told to fail on the n-th call to prove page atomicity.
/// </summary>
internal sealed class RecordingAuditPort : IConnectAuditPort
{
    private readonly IConnectAuditPort _port;
    private int _calls;

    public RecordingAuditPort(IAuditWriter writer)
    {
        var production = T06bContract.CreateAuditPort(writer);
        UsesProductionPort = production is not null;
        _port = production ?? new StandInAuditPort(writer);
    }

    /// <summary>False while the production port does not exist (pinned by <see cref="ConnectAuditPortTests"/>).</summary>
    public bool UsesProductionPort { get; }

    public int? FailOnCall { get; set; }

    /// <summary>The n-th call also inserts one event id twice, so PostgreSQL raises a unique violation (23505).</summary>
    public int? DuplicateIdOnCall { get; set; }

    /// <summary>When set, every call raises a database error with this SQLSTATE (a systemic fault, review T06a-5).</summary>
    public string? FailEveryCallWithSqlState { get; set; }

    /// <summary>Runs on every call (e.g. to move a <see cref="ManualClock"/> while a page is applied).</summary>
    public Action? OnCall { get; set; }

    public async Task RecordAsync(ConnectAuditRecord record, DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(transaction);
        OnCall?.Invoke();
        var call = Interlocked.Increment(ref _calls);
        if (FailEveryCallWithSqlState is { } state)
        {
            throw new PostgresException("Simulated systemic database error.", "ERROR", "ERROR", state);
        }

        if (call == FailOnCall)
        {
            throw new InvalidOperationException("Simulated audit store failure.");
        }

        await _port.RecordAsync(record, transaction, cancellationToken);
        if (call == DuplicateIdOnCall)
        {
            await InsertSameIdTwiceAsync(record.CompanyId, transaction, cancellationToken);
        }
    }

    /// <summary>A real integrity error (23505) inside the page transaction.</summary>
    private static async Task InsertSameIdTwiceAsync(Guid companyId, DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO core.audit_events (id, occurred_at, actor_display, company_id, action, outcome)
            VALUES (@id, now(), 'system:test', @company, 'test.duplicate', 'success'),
                   (@id, now(), 'system:test', @company, 'test.duplicate', 'success')
            """,
            (NpgsqlConnection)transaction.Connection!,
            (NpgsqlTransaction)transaction);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("company", companyId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Used only until <see cref="T06bContract.AuditPortType"/> exists.</summary>
    private sealed class StandInAuditPort : IConnectAuditPort
    {
        private readonly IAuditWriter _writer;

        public StandInAuditPort(IAuditWriter writer)
        {
            _writer = writer;
        }

        public Task RecordAsync(ConnectAuditRecord record, DbTransaction transaction, CancellationToken cancellationToken) =>
            _writer.AppendAsync(
                new AuditEntry(
                    record.Action,
                    AuditOutcomes.Success,
                    ActorId: null,
                    ConnectAudit.Actor,
                    record.CompanyId,
                    record.ObjectType,
                    record.ObjectId.ToString("D"),
                    record.CorrelationId,
                    record.Changes.Select(c => new Alias.Core.Audit.AuditFieldChange(
                        c.Key,
                        c.Value.Before,
                        c.Value.After,
                        c.Key is "email" or "phone" ? AuditFieldClassification.Personal : AuditFieldClassification.Plain)).ToList()),
                transaction,
                cancellationToken);
    }
}

/// <summary>Captures every log entry: formatted message, structured values and exception text.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _entries = new();

    public IReadOnlyCollection<string> Entries => _entries;

    public string AllText => string.Join('\n', _entries);

    public ILogger<T> CreateLogger<T>() => new Logger<T>(this);

    public ILogger CreateLogger(string categoryName) => new Logger<object>(this);

    public void Dispose()
    {
    }

    private sealed class Logger<T> : ILogger<T>
    {
        private readonly CapturingLoggerProvider _provider;

        public Logger(CapturingLoggerProvider provider)
        {
            _provider = provider;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? string.Join(", ", pairs.Select(p => $"{p.Key}={p.Value}"))
                : string.Empty;
            _provider._entries.Enqueue($"{logLevel} {eventId.Name} {formatter(state, exception)} [{values}] {exception}");
        }
    }
}
