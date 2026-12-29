namespace Alias.HealthProbe;

/// <summary>
/// Exit code 0 when <c>ALIAS_HEALTH_URL</c> (default: the image's HTTP port) answers 200, otherwise 1. Certificates are
/// always verified: for a self-signed one, <c>SSL_CERT_FILE</c> names the certificate to trust.
/// </summary>
public static class Program
{
    private const string DefaultUrl = "http://localhost:8080/health/live";

    public static async Task<int> Main()
    {
        var value = Environment.GetEnvironmentVariable("ALIAS_HEALTH_URL") is { Length: > 0 } configured ? configured : DefaultUrl;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || !url.IsLoopback)
        {
            await Console.Error.WriteLineAsync("ALIAS_HEALTH_URL must be an absolute address on localhost.").ConfigureAwait(false);
            return 1;
        }

        try
        {
            using var handler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(4) };
            using var response = await client.GetAsync(url).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.OK)
            {
                return 0;
            }

            await Console.Error.WriteLineAsync($"The host answered {(int)response.StatusCode}.").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            await Console.Error.WriteLineAsync("The host did not answer: " + (ex.InnerException ?? ex).Message).ConfigureAwait(false);
        }

        return 1;
    }
}
