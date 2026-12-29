using System.Net;
using System.Text;
using System.Text.Json;
using Alias.Connect.Abstractions.Adapters;
using Alias.Connect.Adapters.Mock;
using Alias.Connect.Runtime;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alias.Crm.IntegrationTests.Connect;

/// <summary>One row of <c>connect.sync_runs</c>.</summary>
internal sealed record RunRow(Guid Id, string Status, Guid? TriggeredBy, int Read, int Created, string? ErrorSummary);

/// <summary>
/// The real CRM host with the mock ERP registered from the test project, a company, and a signed-in user holding
/// <c>connect.sync.run</c> and <c>core.audit.read</c>. The data helpers and the mock ERP come from <see cref="ConnectHarness"/>;
/// the runtime, resolver, port and audit are the host's own. Credentials are generated per connection and handed over through
/// the bound environment variable, removed on dispose.
/// </summary>
internal sealed class ConnectSession : IAsyncDisposable
{
    private readonly List<string> _variables = new();

    private ConnectSession(ConnectHarness data, CrmHost host, ApiClient client, TestUser user)
    {
        Data = data;
        Host = host;
        Client = client;
        User = user;
    }

    public ConnectHarness Data { get; }

    public CrmHost Host { get; }

    public ApiClient Client { get; }

    public TestUser User { get; }

    public Guid Company => Data.CompanyId;

    public MockErp Erp => Data.Erp;

    /// <summary>Completes when the server sees that the client of a start request is gone.</summary>
    public Task ClientGone => Host.Services.GetRequiredService<ClientGoneSignal>().Seen;

    /// <summary>Everything the host logged.</summary>
    public CapturingLoggerProvider Logs => Data.Logs;

    public static async Task<ConnectSession> StartAsync(PostgresFixture db, params (string Key, string Value)[] settings)
    {
        ArgumentNullException.ThrowIfNull(db);
        var data = await ConnectHarness.CreateAsync(db);
        var role = await AuthData.RoleAsync(db.App(), ConnectContract.Permission, AuditContract.AuditReadPermission);
        var user = await AuthData.UserAsync(db.App(), (data.CompanyId, role));
        var host = ConnectApi.NewHost(db, data, settings);
        var client = host.NewClient();
        await client.StartSessionAsync(user);
        return new ConnectSession(data, host, client, user);
    }

    /// <summary>A connection with its own bound credential reference; the variable holds the credential the mock ERP expects.</summary>
    public async Task<Guid> ConnectionAsync(bool enabled = true, Guid? companyId = null, string? displayName = null)
    {
        var id = await Data.ConnectionAsync(enabled: enabled, companyId: companyId);
        await SetReferenceAsync(id, ConnectContract.CredentialReference(id));
        SetVariable(ConnectContract.CredentialVariable(id), Data.Credential);
        if (displayName is not null)
        {
            await Sql.ExecAsync(
                Data.Db.App(), "UPDATE connect.connections SET display_name = @n WHERE id = @id", ("n", displayName), ("id", id));
        }

        return id;
    }

    public Task SetReferenceAsync(Guid connectionId, string reference) =>
        Sql.ExecAsync(
            Data.Db.App(), "UPDATE connect.connections SET secret_reference = @r WHERE id = @id", ("r", reference), ("id", connectionId));

    public Task SetEnabledAsync(Guid connectionId, bool enabled) =>
        Sql.ExecAsync(
            Data.Db.App(), "UPDATE connect.connections SET is_enabled = @e WHERE id = @id", ("e", enabled), ("id", connectionId));

    /// <summary>Sets a process environment variable for the duration of the session (names are unique per test).</summary>
    public void SetVariable(string name, string value)
    {
        Environment.SetEnvironmentVariable(name, value);
        _variables.Add(name);
    }

    public Task<HttpResponseMessage> StartRunAsync(Guid connectionId, string? idempotencyKey = null, ApiClient? client = null) =>
        ConnectApi.PostAsync(client ?? Client, Company, ConnectApi.Body(connectionId), idempotencyKey);

    /// <summary>Starts a run and asserts 201; returns the run record (detached) and the exact response text.</summary>
    public async Task<(JsonElement Run, string Text)> RunOkAsync(Guid connectionId, string? idempotencyKey = null)
    {
        using var response = await StartRunAsync(connectionId, idempotencyKey);
        return await ConnectApi.AssertRunCreatedAsync(response);
    }

    /// <summary>A second browser tab of the same user.</summary>
    public ApiClient CopyClient()
    {
        var copy = Host.NewClient();
        copy.ImportSession(Client);
        return copy;
    }

    public async Task<List<RunRow>> RunsAsync(Guid connectionId)
    {
        await using var connection = new Npgsql.NpgsqlConnection(Data.Db.App());
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new Npgsql.NpgsqlCommand(
            """
            SELECT id, status, triggered_by, records_read, records_created, error_summary
            FROM connect.sync_runs WHERE connection_id = @c ORDER BY started_at, id
            """,
            connection);
        command.Parameters.AddWithValue("c", connectionId);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<RunRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(new RunRow(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.GetInt32(3),
                reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        return rows;
    }

    /// <summary>Waits until the mock ERP has received <paramref name="calls"/> calls; fails at once if the request ended first.</summary>
    public async Task WaitForErpCallAsync(int calls, Task<HttpResponseMessage> request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (Erp.CallCount < calls)
        {
            if (request.IsCompleted)
            {
                using var response = await request;
                var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
                Assert.Fail($"the start answered {(int)response.StatusCode} before ERP call {calls}: {body}");
            }

            Assert.True(DateTime.UtcNow < deadline, $"ERP call {calls} not reached within 30 s");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var name in _variables)
        {
            Environment.SetEnvironmentVariable(name, null);
        }

        Client.Dispose();
        await Host.DisposeAsync();
        await Data.DisposeAsync();
    }
}

/// <summary>
/// Reports <c>RequestAborted</c> of a start request. A disconnect test needs it: without it, a cancellation that never reached
/// the server would look like a run that survives a disconnect.
/// </summary>
internal sealed class ClientGoneSignal : IStartupFilter
{
    private readonly TaskCompletionSource _seen = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Seen => _seen.Task;

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, pipeline) =>
        {
            using var registration = context.Request.Path == ConnectContract.SyncRuns && HttpMethod.Post.Method == context.Request.Method
                ? context.RequestAborted.Register(() => _seen.TrySetResult())
                : default;
            await pipeline(context);
        });
        next(app);
    };
}

/// <summary>Requests and assertions shared by the T06b tests.</summary>
internal static class ConnectApi
{
    /// <summary>
    /// A held ERP call must outlast every wait of the test (T06a review L-1): long call timeout, and a lease that outlives a
    /// fully retried call.
    /// </summary>
    public static readonly (string Key, string Value)[] HeldCalls =
    {
        (ConnectContract.Settings.Runtime + ":CallTimeout", "00:02:00"),
        (ConnectContract.Settings.Runtime + ":LeaseDuration", "00:07:00")
    };

    /// <summary>The CRM host with the mock ERP adapter and the log capture of <paramref name="data"/>, page size 5.</summary>
    public static CrmHost NewHost(PostgresFixture db, ConnectHarness data, params (string Key, string Value)[] settings)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(data);
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        all.Add(ConnectContract.Settings.Runtime + ":PageSize", "5");
        all.Add(ConnectContract.Settings.Runtime + ":BaseBackoff", "00:00:00.005");
        all.Add(ConnectContract.Settings.Runtime + ":MaxBackoff", "00:00:00.050");
        foreach (var (key, value) in settings)
        {
            all[key] = value;
        }

        return new CrmHost(
            db.App(),
            services =>
            {
                services.AddSingleton<IErpAdapter>(new MockErpAdapter(data.Erp));
                services.AddSingleton<ILoggerProvider>(data.Logs);
                services.AddSingleton<ClientGoneSignal>();
                services.AddSingleton<IStartupFilter>(sp => sp.GetRequiredService<ClientGoneSignal>());
            },
            all);
    }

    public static string NewKey() => "t06b-" + Guid.NewGuid().ToString("N");

    public static Dictionary<string, object?> Body(Guid connectionId, string? objectType = ConnectContract.Customers)
    {
        var body = new Dictionary<string, object?>(StringComparer.Ordinal);
        body.Add("connectionId", connectionId);
        body.Add("object", objectType);
        return body;
    }

    public static Task<HttpResponseMessage> PostAsync(ApiClient client, Guid? company, object body, string? idempotencyKey = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        if (idempotencyKey is not null)
        {
            headers.Add(ConnectContract.IdempotencyHeader, idempotencyKey);
        }

        return client.SendAsync(HttpMethod.Post, ConnectContract.SyncRuns, body, company, headers: headers);
    }

    public static Task<HttpResponseMessage> GetRunAsync(ApiClient client, Guid? company, Guid id)
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendAsync(HttpMethod.Get, ConnectContract.Run(id), company: company);
    }

    /// <summary>
    /// Sends an exact JSON text to the start endpoint with the session of <paramref name="session"/> and the caller's own
    /// token, so that a test can send malformed JSON or disconnect.
    /// </summary>
    public static async Task<HttpResponseMessage> PostRawAsync(
        ConnectSession session,
        string json,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var handler = session.Host.Server.CreateHandler(context => context.Connection.RemoteIpAddress = session.Client.RemoteIp);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ConnectContract.SyncRuns, UriKind.Relative));
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        request.Headers.Add("Cookie", string.Join("; ", session.Client.Cookies.Select(c => c.Key + "=" + c.Value)));
        request.Headers.Add(AuthContract.CompanyHeader, session.Company.ToString("D"));
        request.Headers.TryAddWithoutValidation(AuthContract.AntiforgeryHeader, session.Client.AntiforgeryToken);
        if (idempotencyKey is not null)
        {
            request.Headers.Add(ConnectContract.IdempotencyHeader, idempotencyKey);
        }

        return await http.SendAsync(request, cancellationToken);
    }

    /// <summary>Asserts 201, the exact run-record shape and the Location header.</summary>
    public static async Task<(JsonElement Run, string Text)> AssertRunCreatedAsync(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"expected 201, got {(int)response.StatusCode}: {text}");
        using var json = JsonDocument.Parse(text);
        var run = json.RootElement.Clone();
        AssertRunShape(run);
        Assert.Equal(ConnectContract.Run(Id(run)), response.Headers.Location?.OriginalString);
        return (run, text);
    }

    public static void AssertRunShape(JsonElement run)
    {
        AssertExactProperties(run, ConnectContract.RunFields);
        AssertExactProperties(run.GetProperty("counters"), ConnectContract.CounterFields);
        Assert.Equal(ConnectContract.Customers, run.GetProperty("object").GetString());
        foreach (var name in new[] { "startedAt", "finishedAt" })
        {
            var time = run.GetProperty(name).GetString()!;
            Assert.True(time.EndsWith('Z') || time.EndsWith("+00:00", StringComparison.Ordinal), name + " is not UTC: " + time);
        }
    }

    public static void AssertExactProperties(JsonElement element, IReadOnlyList<string> expected) =>
        Assert.Equal(
            expected.Order(StringComparer.Ordinal),
            element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));

    public static Guid Id(JsonElement run) => run.GetProperty("id").GetGuid();

    public static string? Status(JsonElement run) => run.GetProperty("status").GetString();

    public static int Counter(JsonElement run, string name) => run.GetProperty("counters").GetProperty(name).GetInt32();

    /// <summary>Asserts 400 <c>validation-failed</c> with exactly one list-form error on <paramref name="field"/>.</summary>
    public static async Task AssertFieldErrorAsync(HttpResponseMessage response, string field, string messageKey)
    {
        using var problem = await Api.AssertProblemAsync(response, ConnectContract.Problems.ValidationFailed);
        var errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.ValueKind == JsonValueKind.Array, "errors is not the list form: " + errors.GetRawText());
        var error = Assert.Single(errors.EnumerateArray());
        Assert.Equal(field, error.GetProperty("field").GetString());
        Assert.Equal(messageKey, error.GetProperty("messageKey").GetString());
    }

    /// <summary>Asserts 409 <c>sync-already-running</c>; returns <c>activeRunId</c>.</summary>
    public static async Task<Guid> AssertAlreadyRunningAsync(HttpResponseMessage response)
    {
        using var problem = await Api.AssertProblemAsync(response, ConnectContract.Problems.AlreadyRunning);
        return problem.RootElement.GetProperty("activeRunId").GetGuid();
    }

    /// <summary>The problem body without the members that legitimately differ between two requests.</summary>
    public static async Task<string> ComparableProblemAsync(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return string.Join('\n', json.RootElement.EnumerateObject()
            .Where(p => p.Name is not ("traceId" or "instance"))
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => p.Name + "=" + p.Value.GetRawText()));
    }

    /// <summary>Resolves a host service, naming the missing registration when there is none.</summary>
    public static T Service<T>(IServiceScope scope)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(scope);
        var service = scope.ServiceProvider.GetService<T>();
        Assert.True(service is not null, $"T06b contract: the CRM host does not register {typeof(T).Name}");
        return service!;
    }

    public static SyncRunRequest Request(Guid companyId, Guid connectionId) =>
        new(companyId, connectionId, ConnectContract.Customers, TriggeredBy: null);
}
