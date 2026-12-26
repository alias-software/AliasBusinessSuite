using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Alias.Crm.IntegrationTests.Auth;

/// <summary>
/// Starts the real CRM host (<c>Program</c>) to see whether it refuses to start, and why.
/// <para>
/// <c>WebApplicationFactory</c> cannot tell reliably. It runs the entry point on a second thread and, once the host is built,
/// reads that host's services from the first. When the start fails fast, <c>Program</c> has already disposed the host, and the
/// factory reports <see cref="ObjectDisposedException"/> instead of the reason. Here the entry point is a plain call: what it
/// throws is the reason, and there is no second thread to race with.
/// </para>
/// </summary>
internal static class HostStart
{
    private const string HostingListener = "Microsoft.Extensions.Hosting";

    private const string HostBuiltEvent = "HostBuilt";

    /// <summary>The call that the current thread is making; hosts of tests running in parallel do not see it.</summary>
    private static readonly AsyncLocal<Attempt?> Current = new();

    /// <summary>
    /// Runs <c>Program</c> with <paramref name="settings"/> as command-line settings, on Kestrel with a free loopback port.
    /// Returns the exception that stopped it, or null when the host really started (it is then stopped again). An entry point
    /// that ends in any other way fails the test.
    /// </summary>
    public static async Task<Exception?> RefusalAsync(IEnumerable<KeyValuePair<string, string>> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        all["environment"] = Environments.Development; // as WebApplicationFactory does
        all["applicationName"] = typeof(Program).Assembly.GetName().Name!;
        all["contentRoot"] = AppContext.BaseDirectory;
        all["urls"] = "http://127.0.0.1:0";
        foreach (var (key, value) in settings)
        {
            all[key] = value;
        }

        var args = all.Select(s => "--" + s.Key + "=" + s.Value).ToArray();
        var attempt = new Attempt();
        using var subscription = DiagnosticListener.AllListeners.Subscribe(attempt);

        // A thread of its own: the entry point blocks until the host has stopped.
        var ended = await Task.Factory.StartNew(
            () => Run(args, attempt),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        if (ended.Failure is null)
        {
            Assert.True(
                attempt.Started,
                "the entry point ended with code " + ended.ExitCode.ToString(CultureInfo.InvariantCulture) + " without starting the host or giving a reason");
        }
        else
        {
            Assert.False(attempt.Started, "the host started and failed later: " + ended.Failure);
        }

        return ended.Failure;
    }

    private static (int ExitCode, Exception? Failure) Run(string[] args, Attempt attempt)
    {
        Current.Value = attempt;
        try
        {
            var main = typeof(Program).Assembly.EntryPoint!;
            var exitCode = main.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, new object[] { args }, CultureInfo.InvariantCulture);
            return ((int)exitCode!, null);
        }
#pragma warning disable CA1031 // The exception is the result.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return (0, exception);
        }
    }

    /// <summary>Hears when the host of one call is built, and stops that host as soon as it has started.</summary>
    private sealed class Attempt : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
    {
        private volatile bool _started;

        public bool Started => _started;

        public void OnNext(DiagnosticListener value)
        {
            if (Current.Value == this && value.Name == HostingListener)
            {
                value.Subscribe(this);
            }
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (Current.Value != this || value.Key != HostBuiltEvent)
            {
                return;
            }

            var lifetime = ((IHost)value.Value!).Services.GetRequiredService<IHostApplicationLifetime>();
            lifetime.ApplicationStarted.Register(() =>
            {
                _started = true;
                lifetime.StopApplication();
            });
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }
}
