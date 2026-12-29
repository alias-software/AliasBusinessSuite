using System.Net;
using System.Text;
using Alias.DemoSetup;

namespace Alias.Crm.IntegrationTests.Demo;

/// <summary>Exit codes and messages of the demo's sync and audit steps, against invented answers.</summary>
public sealed class DemoScenarioTests
{
    private const string Succeeded =
        """{"status":"succeeded","errorSummary":null,"counters":{"created":12,"updated":0,"unchanged":0}}""";

    [Fact(DisplayName = "The sync step succeeds when the read-only user is refused and the run succeeds")]
    public async Task ASuccessfulSyncReturnsZero()
    {
        using var host = new FakeHost((HttpStatusCode.Forbidden, "{}"), (HttpStatusCode.Created, Succeeded));

        var (exitCode, output, error) = await RunAsync(host, "sync");

        Assert.Equal(0, exitCode);
        Assert.Contains("12 created", output, StringComparison.Ordinal);
        Assert.Empty(error);
    }

    [Fact(DisplayName = "The sync step fails and starts nothing more when the read-only user is not refused")]
    public async Task AMissingRefusalStopsTheStep()
    {
        using var host = new FakeHost((HttpStatusCode.Created, Succeeded), (HttpStatusCode.Created, Succeeded));

        var (exitCode, _, error) = await RunAsync(host, "sync");

        Assert.Equal(1, exitCode);
        Assert.Equal(1, host.SyncStarts);
        Assert.Contains("NOT refused", error, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "The sync step fails and prints the summary when the run does not succeed")]
    public async Task AFailedRunReturnsAnError()
    {
        using var host = new FakeHost(
            (HttpStatusCode.Forbidden, "{}"),
            (HttpStatusCode.Created, """{"status":"failed","errorSummary":"erp-unavailable: 3 attempts","counters":{"created":0,"updated":0,"unchanged":0}}"""));

        var (exitCode, _, error) = await RunAsync(host, "sync");

        Assert.Equal(1, exitCode);
        Assert.Contains("erp-unavailable: 3 attempts", error, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "An unexpected answer gives a message, not a stack trace")]
    [InlineData("<html>")]
    [InlineData("{}")]
    [InlineData("[]")]
    public async Task AnUnexpectedAnswerGivesAMessage(string body)
    {
        using var host = new FakeHost((HttpStatusCode.Forbidden, "{}"), (HttpStatusCode.Created, body)) { AuditBody = body };

        foreach (var step in new[] { "sync", "audit" })
        {
            var (exitCode, _, error) = await RunAsync(host, step);
            Assert.Equal(1, exitCode);
            Assert.StartsWith("The demo did not answer as expected:", error, StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "A timeout gives a message, not a stack trace")]
    public async Task ATimeoutGivesAMessage()
    {
        using var host = new FakeHost { TimesOut = true };

        var (exitCode, _, error) = await RunAsync(host, "audit");

        Assert.Equal(1, exitCode);
        Assert.Contains("no answer within 6 minutes", error, StringComparison.Ordinal);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(FakeHost host, string step)
    {
        host.Rewind();
        using var output = new StringWriter();
        using var error = new StringWriter();
        using var scenario = new DemoScenario(new Uri("https://localhost"), new Forwarder(host), "unused");
        var exitCode = await scenario.RunAsync(step, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Lets one fake serve several scenarios: a scenario disposes the handler it is given.</summary>
    private sealed class Forwarder : HttpMessageHandler
    {
        private readonly FakeHost _host;

        public Forwarder(FakeHost host) => _host = host;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _host.AnswerAsync(request);
    }

    private sealed class FakeHost : IDisposable
    {
        private readonly (HttpStatusCode Status, string Body)[] _syncAnswers;
        private readonly List<HttpResponseMessage> _responses = new();

        public FakeHost(params (HttpStatusCode Status, string Body)[] syncAnswers) => _syncAnswers = syncAnswers;

        public string AuditBody { get; init; } = "{}";

        public bool TimesOut { get; init; }

        public int SyncStarts { get; private set; }

        public void Rewind() => SyncStarts = 0;

        public Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request)
        {
            if (TimesOut)
            {
                throw new TaskCanceledException();
            }

            return Task.FromResult(request.RequestUri!.AbsolutePath switch
            {
                "/api/v1/auth/login" or "/api/v1/auth/logout" => Answer(HttpStatusCode.NoContent, ""),
                "/api/v1/auth/antiforgery" => Answer(HttpStatusCode.OK, """{"headerName":"X-XSRF-TOKEN","requestToken":"t"}"""),
                "/api/v1/core/audit-events" => Answer(HttpStatusCode.OK, AuditBody),
                "/api/v1/connect/sync-runs" => Answer(_syncAnswers[SyncStarts].Status, _syncAnswers[SyncStarts++].Body),
                _ => Answer(HttpStatusCode.NotFound, "")
            });
        }

        public void Dispose() => _responses.ForEach(static response => response.Dispose());

        private HttpResponseMessage Answer(HttpStatusCode status, string body)
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            _responses.Add(response);
            return response;
        }
    }
}
