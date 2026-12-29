using System.Reflection;
using Alias.Connect.Abstractions.Accounts;
using Alias.Connect.Runtime;
using Alias.Core.Audit;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// T06b contract: what the T06b acceptance tests rely on (written test-first by QA from the T06b brief, T04 brief item 7,
/// the T04/T06a handover gates, ADR-0004/0006/0007/0008/0014 and the lead's decisions of 2026-12-26). The implementer
/// builds exactly this; any change is agreed with QA and written here.
/// <list type="bullet">
/// <item><b>Endpoints</b> (<see cref="Endpoints"/>): policy <see cref="Permission"/> on all three; company from
/// <c>ICompanyContext</c> only; unknown JSON members (<c>companyId</c> included) are ignored.</item>
/// <item><b>Start</b> <c>POST</c> <see cref="SyncRuns"/>, body <c>{ "connectionId": "&lt;uuid&gt;", "object": "customers" }</c>,
/// antiforgery. Synchronous. 201 + <c>Location</c> = <see cref="Run"/> + the run record for <b>every</b> run that was
/// started, whatever its final status (<c>succeeded</c>, <c>partial</c>, <c>failed</c>, <c>interrupted</c>).
/// <c>sync_runs.triggered_by</c> = the user (T06a G2). Errors: <see cref="Problems"/>; a missing or null
/// <c>connectionId</c>/<c>object</c> → <see cref="Keys.Required"/> on that field; an unsupported object →
/// <see cref="Keys.ObjectUnsupported"/> on <c>object</c>; invalid JSON → 400 <c>validation-failed</c> /
/// <see cref="Keys.MalformedBody"/>, and so does a <c>connectionId</c> that is not a UUID (D-38, as in T05). Unknown and
/// foreign connection ids give the same 404.</item>
/// <item><b>Start unavailable</b> (D-38): a lock or statement timeout before the run row exists → 503
/// <see cref="Problems.Unavailable"/> with <c>Retry-After</c> in whole seconds (at least 1). No run, no start audit row, no ERP
/// call; not stored by the idempotency filter, so a retry with the same key can succeed.</item>
/// <item><b>Limits</b> (fix round 1): <c>Connect:SyncRuns:MaxConcurrent</c> [10 per host] and <c>MaxConcurrentPerCompany</c>
/// [5], without queuing; a start over either gets the same <see cref="Problems.Unavailable"/>. The host refuses to start when
/// <c>Maximum Pool Size</c> is below 2 x <c>MaxConcurrent</c> + 10.</item>
/// <item><b>End not recorded</b> (fix round 1): after 3 attempts the answer is 201 with status <c>running</c>, until the lease
/// expires. <c>errorSummary</c> never holds text of the database, the adapter or a library: that is only in the log,
/// redacted.</item>
/// <item><b>Run lifetime:</b> not tied to <c>RequestAborted</c>. Bounded by <see cref="Settings.MaxDuration"/> [00:05:00] and
/// host shutdown; when the bound is reached the run ends <c>interrupted</c> and the answer is still 201.</item>
/// <item><b>Run record JSON:</b> exactly <see cref="RunFields"/>; <c>counters</c> exactly <see cref="CounterFields"/>
/// (<c>unchanged</c> = <c>records_skipped</c>, <c>deadLettered</c> = <c>records_failed</c>); UTC ISO-8601 times;
/// <c>errorSummary</c> present and null when there is none. <c>GET</c> <see cref="RunTemplate"/> returns the same
/// record.</item>
/// <item><b>Connections</b> <c>GET</c> <see cref="Connections"/>: exactly <see cref="ListFields"/>, items exactly
/// <see cref="ConnectionFields"/>, never the credential reference or the settings; <c>pageSize</c> 1–100,
/// default <see cref="DefaultPageSize"/>, echoed; order <c>displayName</c>, then <c>id</c>, both ascending (D-38).</item>
/// <item><b>Idempotency</b> (T05 endpoint filter): operation <see cref="StartOperation"/>. 201 is stored and replayed (also
/// for a <c>failed</c> run); 409, 404, 400 and 503 are not stored. The record completes although the client disconnected.</item>
/// <item><b>User audit:</b> one <see cref="StartedAction"/> success row per started run (actor = user, company, object type
/// <see cref="RunObjectType"/>, object id = run id in <c>D</c> format, correlation id = the request's trace id),
/// committed in the transaction that inserts the run row, before any ERP call (D-43, replaces the request's unit of work). If
/// it cannot be written there is no run. An interrupted run keeps it. None for a replay or a refused start.</item>
/// <item><b>Sync audit</b> (T04 item 7): <see cref="AuditPortType"/> implements <see cref="IConnectAuditPort"/> with the
/// constructor <c>(IAuditWriter)</c> over <c>AppendAsync(entry, DbTransaction, ct)</c>: actor <c>system:connect</c>, actor id
/// null, client IP null, correlation id = sync run id, <c>email</c> and <c>phone</c> <c>Personal</c>.</item>
/// <item><b>Host services</b> (resolved by the tests in a DI scope of the host): <see cref="SyncRunner"/>,
/// <see cref="IAccountUpsertPort"/>, <see cref="IConnectAuditPort"/>. Adapters come from every registered
/// <c>IErpAdapter</c>; the tests add the mock with <c>ConfigureTestServices</c>.</item>
/// <item><b>Company scope</b> (security gate F-10): every <c>ConnectDbContext</c> and <c>CrmDbContext</c> used by a run carries
/// the scope of the DI scope that owns the runner (in HTTP: the request's validated company), so filters and guard apply. In
/// scope A, a run requested for company B is <see cref="SyncConnectionNotFound"/>; a port write for B throws
/// <c>CompanyScopeViolationException</c>; without a scope nothing is read or written. How the factory is built is not
/// pinned, except that <c>src/</c> constructs a module context directly only in the architecture test's allow-list.</item>
/// <item><b>Lease and timeouts</b> (F8): <c>ConnectRuntimeOptions</c>, bound to section <see cref="Settings.Runtime"/>, gains
/// <c>LockTimeout</c> [5 s] and <c>StatementTimeout</c> [30 s], each positive and shorter than <c>LeaseDuration</c>
/// (<c>Validate()</c> throws <see cref="ArgumentOutOfRangeException"/>; the host refuses to start). A lock or statement
/// timeout fails the page: rolled back, watermark kept, run <c>failed</c>. A connection disabled mid-run stops the run before
/// the next page is applied: <c>failed</c>, error summary <see cref="DisabledSummary"/>.</item>
/// <item><b>Credential binding</b> (F5, the brief's recommended mechanism): the reference of a connection is
/// <see cref="CredentialReference"/>; the id is <b>upper-case</b> hexadecimal because the T06a <c>env:</c> allow-list accepts
/// capitals and digits only. Any other <c>env:</c> reference fails the run as a configuration error before the value is read
/// or the ERP is called. The seeder writes the bound reference.</item>
/// <item><b>Mock gating</b> (ADR-0014 rule 6): <see cref="Settings.MockEnabled"/> registers the mock in <c>Development</c>,
/// <c>Test</c> and <c>Demo</c> only; in any other environment the flag makes the start fail with a message naming the key.</item>
/// <item><b>Changes the implementer may make to existing tests</b> (nothing else): the constructor calls in
/// <c>ConnectHarness.Runner()</c>; the resolver call signature in <c>CredentialRedactionTests</c>; the namespace, project
/// reference and lock-file changes of the ADR-0014 rename.</item>
/// </list>
/// </summary>
internal static class ConnectContract
{
    public const string SyncRuns = "/api/v1/connect/sync-runs";

    public const string RunTemplate = "/api/v1/connect/sync-runs/{id}";

    public const string Connections = "/api/v1/connect/connections";

    public const string Permission = "connect.sync.run";

    public const string Customers = "customers";

    public const string StartOperation = "connect.sync-runs.start";

    public const string StartedAction = "connect.sync_run.started";

    public const string RunObjectType = "connect.sync_run";

    public const string DisabledSummary = "connection-disabled";

    public const string AuditPortType = "Alias.Connect.Runtime.Audit.ConnectAuditPort";

    /// <summary>Same header as T05 (its contract is on another branch).</summary>
    public const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>Same value as <c>AccountsContract.DefaultPageSize</c> (its contract is on another branch).</summary>
    public const int DefaultPageSize = 25;

    public const string OpenApiDocument = "openapi/crm.v1.json";

    public static readonly TimeSpan DefaultLockTimeout = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan DefaultStatementTimeout = TimeSpan.FromSeconds(30);

    public static IReadOnlyList<string> Endpoints { get; } = new[]
    {
        "POST " + SyncRuns,
        "GET " + RunTemplate,
        "GET " + Connections
    };

    public static IReadOnlyList<string> RunFields { get; } = new[]
    {
        "id", "connectionId", "object", "status", "startedAt", "finishedAt", "counters", "errorSummary"
    };

    public static IReadOnlyList<string> CounterFields { get; } = new[] { "read", "created", "updated", "unchanged", "deadLettered" };

    public static IReadOnlyList<string> ConnectionFields { get; } = new[]
    {
        "id", "displayName", "adapterType", "adapterProfile", "isEnabled"
    };

    public static IReadOnlyList<string> ListFields { get; } = new[] { "items", "page", "pageSize", "totalCount" };

    public static string Run(Guid id) => SyncRuns + "/" + id.ToString("D");

    /// <summary>Name of the only environment variable a connection may read its credential from.</summary>
    public static string CredentialVariable(Guid connectionId) =>
        "ALIAS_ERP_" + connectionId.ToString("N").ToUpperInvariant() + "_CREDENTIAL";

    public static string CredentialReference(Guid connectionId) => "env:" + CredentialVariable(connectionId);

    /// <summary>The production audit port over <paramref name="writer"/>, or null until the type exists.</summary>
    public static IConnectAuditPort? CreateAuditPort(IAuditWriter writer)
    {
        var type = typeof(SyncRunner).Assembly.GetType(AuditPortType);
        var constructor = type?.GetConstructor(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
            new[] { typeof(IAuditWriter) });
        return constructor?.Invoke(new object[] { writer }) as IConnectAuditPort;
    }

    /// <summary>Message keys (D-34 dotted snake_case; the brief's camelCase keys are rewritten).</summary>
    public static class Keys
    {
        public const string Failed = "validation.failed";

        public const string Required = "validation.required";

        public const string MalformedBody = "validation.malformed_body";

        public const string Page = "validation.page";

        public const string PageSize = "validation.page_size";

        public const string ObjectUnsupported = "connect.sync.object_unsupported";
    }

    public static class Problems
    {
        /// <summary>400 with <c>errors: [{ field, messageKey, params? }]</c>.</summary>
        public static readonly AuthContract.ProblemType ValidationFailed = new(400, "validation-failed", Keys.Failed);

        public static readonly AuthContract.ProblemType MalformedBody = new(400, "validation-failed", Keys.MalformedBody);

        /// <summary>409 with the extension <c>activeRunId</c>.</summary>
        public static readonly AuthContract.ProblemType AlreadyRunning = new(409, "sync-already-running", "connect.sync.already_running");

        public static readonly AuthContract.ProblemType ConnectionDisabled = new(409, "connection-disabled", "connect.connection.disabled");

        /// <summary>503 with <c>Retry-After</c>: lock or statement timeout before the run row exists (D-38).</summary>
        public static readonly AuthContract.ProblemType Unavailable = new(503, "sync-unavailable", "connect.sync.unavailable");

        /// <summary>T05's 422 (same slug and key).</summary>
        public static readonly AuthContract.ProblemType IdempotencyKeyReused = new(422, "idempotency-key-reused", "idempotency.key_reused");

        /// <summary>Problem types T06b adds to the OpenAPI enums.</summary>
        public static IReadOnlyList<AuthContract.ProblemType> Added { get; } = new[] { AlreadyRunning, ConnectionDisabled, Unavailable };
    }

    /// <summary>Host configuration keys (defaults in brackets).</summary>
    public static class Settings
    {
        /// <summary>Section bound to <c>ConnectRuntimeOptions</c> (same property names).</summary>
        public const string Runtime = "Connect:Runtime";

        /// <summary>Longest run started over HTTP [00:05:00].</summary>
        public const string MaxDuration = "Connect:SyncRuns:MaxDuration";

        /// <summary>Registers the mock adapter [false].</summary>
        public const string MockEnabled = "Connect:Adapters:Mock:Enabled";
    }
}
