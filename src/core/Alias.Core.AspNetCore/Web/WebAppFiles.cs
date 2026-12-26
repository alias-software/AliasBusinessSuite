using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Net.Http.Headers;

namespace Alias.Core.AspNetCore.Web;

/// <summary>One file of the web build, held in memory.</summary>
/// <param name="Immutable">The name contains a content hash, so the content behind it never changes.</param>
internal sealed record WebAppFile(byte[] Content, string ContentType, EntityTagHeaderValue Tag, bool Immutable);

/// <summary>
/// The files of a web build that may be served, read once at start-up. A request only looks up a name in
/// <see cref="Assets"/> and never reaches the file system, so traversal, listings and files added later are impossible.
/// Everything not on the lists below (source maps, dot files, other types, subfolders) is left out.
/// </summary>
internal sealed partial class WebAppFiles
{
    private const string EntryPageName = "index.html";

    private const string FaviconName = "favicon.svg";

    private const string AssetsFolder = "assets";

    private static readonly FrozenDictionary<string, string> AssetTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { ".js", "text/javascript; charset=utf-8" },
        { ".css", "text/css; charset=utf-8" },
        { ".woff2", "font/woff2" },
        { ".svg", "image/svg+xml" },
        { ".png", "image/png" }
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private WebAppFiles(WebAppFile? entryPage, WebAppFile? favicon, FrozenDictionary<string, WebAppFile> assets)
    {
        EntryPage = entryPage;
        Favicon = favicon;
        Assets = assets;
    }

    /// <summary>No web build configured: every lookup misses.</summary>
    public static WebAppFiles None { get; } = new(null, null, FrozenDictionary<string, WebAppFile>.Empty);

    public WebAppFile? EntryPage { get; }

    public WebAppFile? Favicon { get; }

    /// <summary>Files directly under <c>/assets</c>, by exact name.</summary>
    public FrozenDictionary<string, WebAppFile> Assets { get; }

    /// <exception cref="InvalidDataException">The folder is not a complete web build; the message says why.</exception>
    public static WebAppFiles Load(string folder)
    {
        // Only entries found by listing the folder are opened; no path is built from a name.
        var root = new DirectoryInfo(folder);
        if (!root.Exists)
        {
            throw new InvalidDataException($"the folder '{folder}' does not exist");
        }

        var topLevel = root.EnumerateFiles().ToDictionary(static file => file.Name, StringComparer.Ordinal);
        if (!topLevel.TryGetValue(EntryPageName, out var entryFile))
        {
            throw new InvalidDataException($"the folder '{folder}' contains no {EntryPageName}");
        }

        var assets = new Dictionary<string, WebAppFile>(StringComparer.Ordinal);
        foreach (var file in root.EnumerateDirectories().Where(static directory => directory.Name == AssetsFolder)
            .SelectMany(static directory => directory.EnumerateFiles()))
        {
            if (!file.Name.StartsWith('.') && AssetTypes.TryGetValue(file.Extension, out var type))
            {
                assets[file.Name] = Read(file, type, HashedName().IsMatch(file.Name));
            }
        }

        // A page whose script is missing would only show up as a blank screen in the browser.
        var entryPage = Read(entryFile, "text/html; charset=utf-8", immutable: false);
        var missing = AssetReference().Matches(Encoding.UTF8.GetString(entryPage.Content))
            .Select(static match => match.Groups[1].Value)
            .FirstOrDefault(name => !assets.ContainsKey(name));
        if (missing is not null)
        {
            throw new InvalidDataException($"{EntryPageName} refers to /{AssetsFolder}/{missing}, which is missing or not a servable file");
        }

        return new WebAppFiles(
            entryPage,
            topLevel.TryGetValue(FaviconName, out var favicon) ? Read(favicon, AssetTypes[".svg"], immutable: false) : null,
            assets.ToFrozenDictionary(StringComparer.Ordinal));
    }

    private static WebAppFile Read(FileInfo file, string contentType, bool immutable)
    {
        var content = File.ReadAllBytes(file.FullName);
        var tag = new EntityTagHeaderValue("\"" + Convert.ToHexStringLower(SHA256.HashData(content)) + "\"");
        return new WebAppFile(content, contentType, tag, immutable);
    }

    /// <summary>Vite's <c>name-hash.ext</c>, with its 8-character base64url hash.</summary>
    [GeneratedRegex(@"-[A-Za-z0-9_-]{8}\.[a-z0-9]+\z")]
    private static partial Regex HashedName();

    [GeneratedRegex("\"/assets/([^\"]+)\"")]
    private static partial Regex AssetReference();
}
