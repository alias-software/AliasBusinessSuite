using System.Text;

namespace Alias.Crm.IntegrationTests.Web;

/// <summary>
/// T09a contract: the CRM host serves the built web app on the API's origin (ADR-0005). <see cref="PathKey"/> names the
/// build folder; unset = API only.
/// </summary>
internal static class T09aContract
{
    public const string PathKey = "Alias:WebApp:Path";

    /// <summary>
    /// Every anonymous endpoint of the whole host ("METHOD /route"; "ANY" = no method restriction). Client routes such as
    /// <c>/accounts</c> have no endpoint of their own: they answer the entry page of <c>GET /</c>.
    /// </summary>
    public static IReadOnlyList<string> AnonymousEndpoints { get; } = new[]
    {
        "ANY /health/live",
        "GET /",
        "GET /assets/{file}",
        "GET /favicon.svg",
        "HEAD /",
        "HEAD /assets/{file}",
        "HEAD /favicon.svg",
        "POST /api/v1/auth/login",
    };

    /// <summary>Policy of the entry page. No unsafe-inline, unsafe-eval, data: or other origin.</summary>
    public const string PageCsp = "default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self'; "
        + "connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>Policy of every other response: nothing may load.</summary>
    public const string DefaultCsp = "default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
}

/// <summary>A synthetic web build in its own temporary folder, laid out as Vite writes it, plus files that must never be served.</summary>
internal sealed class WebBuild : IDisposable
{
    public const string EntryMarker = "synthetic-entry-page";

    public const string Script = "index-AbCd_123.js";

    public const string ScriptContent = "export const marker = 'script';";

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly string _parent = Directory.CreateTempSubdirectory("alias-web-").FullName;

    public WebBuild()
    {
        Path = System.IO.Path.Combine(_parent, "dist");
        Write("index.html", $"""
            <!doctype html><html lang="fr"><head><title>{EntryMarker}</title>
            <script type="module" crossorigin src="/assets/{Script}"></script>
            <link rel="stylesheet" crossorigin href="/assets/index-AbCd_123.css"></head><body></body></html>
            """);
        Write("favicon.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        Write("assets/" + Script, ScriptContent);
        Write("assets/index-AbCd_123.css", "body{margin:0}");
        Write("assets/Font-AbCd_123.woff2", "font");
        Write("assets/plain.js", "export const marker = 'no hash';");

        // Never served.
        Write("assets/" + Script + ".map", "{\"secret-marker\":1}");
        Write("assets/.hidden.js", "secret-marker");
        Write("assets/notes.txt", "secret-marker");
        Write("assets/nested/inner-AbCd_123.js", "secret-marker");
        Write(".env", "secret-marker");
        Write("other.html", "secret-marker");
        Write("../outside.js", "secret-marker");
    }

    public string Path { get; }

    public Dictionary<string, string> Settings => new(StringComparer.Ordinal) { { T09aContract.PathKey, Path } };

    public void Write(string relativePath, string content)
    {
        var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(Path, relativePath));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content, Utf8);
    }

    public void Delete(string relativePath) => File.Delete(System.IO.Path.Combine(Path, relativePath));

    public void Dispose() => Directory.Delete(_parent, recursive: true);
}
