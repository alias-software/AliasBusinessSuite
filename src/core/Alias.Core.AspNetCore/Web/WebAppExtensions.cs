using Alias.Core.AspNetCore.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Alias.Core.AspNetCore.Web;

/// <summary>Section <c>Alias:WebApp</c>.</summary>
public sealed class WebAppOptions
{
    public const string Section = "Alias:WebApp";

    /// <summary>
    /// Folder of the built web app, absolute or relative to the content root. Empty: the host serves the API only. A folder
    /// that is not a complete build refuses the start. The files are read at start-up; a new build needs a restart.
    /// </summary>
    public string? Path { get; set; }
}

/// <summary>
/// Serves a product's built web app on the API's origin (ADR-0002, ADR-0005). The entry page and the static files are the
/// only anonymous parts; they run before authentication, so they never touch the session or the database.
/// Limits for a new product: the web app cannot have its own page below a server segment (<c>/api</c>, <c>/assets</c>,
/// <c>/health</c>), a handler that writes without an endpoint must run before <c>UseAliasWebSecurity</c>, and a
/// Content-Security-Policy set elsewhere is replaced by <see cref="SecurityHeaders"/>.
/// </summary>
public static class WebAppExtensions
{
    private static readonly string[] ReadMethods = { HttpMethods.Get, HttpMethods.Head };

    /// <summary>First path segments that belong to the server: an unknown path below them is never a page.</summary>
    private static readonly string[] ServerSegments = { "api", "assets", "health" };

    public static IServiceCollection AddAliasWebApp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<WebAppOptions>().BindConfiguration(WebAppOptions.Section).ValidateOnStart();
        services.AddSingleton<WebAppBuild>();
        services.AddSingleton<IValidateOptions<WebAppOptions>>(static sp => sp.GetRequiredService<WebAppBuild>());
        services.AddSingleton(static sp => sp.GetRequiredService<WebAppBuild>().Files);
        return services;
    }

    /// <summary>The anonymous endpoints of the web app. All of them are listed by the AT-M1-02 test.</summary>
    public static IEndpointRouteBuilder MapAliasWebApp(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapMethods("/", ReadMethods, static (HttpContext http, WebAppFiles files) => EntryPage(http, files))
            .AllowAnonymous().ShortCircuit().ExcludeFromDescription();
        app.MapMethods("/favicon.svg", ReadMethods, static (HttpContext http, WebAppFiles files) => Serve(http, files.Favicon))
            .AllowAnonymous().ShortCircuit().ExcludeFromDescription();
        app.MapMethods(
                "/assets/{file}",
                ReadMethods,
                static (HttpContext http, string file, WebAppFiles files) => Serve(http, files.Assets.GetValueOrDefault(file)))
            .AllowAnonymous().ShortCircuit().ExcludeFromDescription();
        return app;
    }

    /// <summary>
    /// Answers the entry page for the web app's own routes (e.g. <c>/accounts</c>). Runs after routing and only for a GET or
    /// HEAD that matched no endpoint. Not a catch-all route: that would take part in the matching of every API path.
    /// </summary>
    internal static IApplicationBuilder UseWebAppRoutes(this IApplicationBuilder app) =>
        app.Use(static (context, next) =>
        {
            var method = context.Request.Method;
            return context.GetEndpoint() is null
                && (HttpMethods.IsGet(method) || HttpMethods.IsHead(method))
                && IsClientRoute(context.Request.Path.Value)
                && context.RequestServices.GetService<WebAppFiles>() is { } files
                    ? EntryPage(context, files).ExecuteAsync(context)
                    : next(context);
        });

    /// <summary>
    /// A page of the web app: not below a server segment, and nothing that looks like a file (a dot), a backslash or an empty
    /// segment. <c>/api%2Fv1</c> counts as below <c>/api</c>, <c>/apiary</c> does not.
    /// </summary>
    internal static bool IsClientRoute(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.AsSpan().ContainsAny('.', '\\') || path.Contains("//", StringComparison.Ordinal))
        {
            return false;
        }

        var rest = path.AsSpan(1);
        foreach (var segment in ServerSegments)
        {
            if (rest.StartsWith(segment, StringComparison.OrdinalIgnoreCase)
                && (rest.Length == segment.Length || !char.IsLetterOrDigit(rest[segment.Length])))
            {
                return false;
            }
        }

        return true;
    }

    private static IResult EntryPage(HttpContext http, WebAppFiles files)
    {
        if (files.EntryPage is not { } page)
        {
            return Problems.Create(
                StatusCodes.Status404NotFound,
                ProblemSlugs.NotFound,
                "The web application is not installed on this server.",
                MessageKeys.ResourceNotFound);
        }

        http.Response.Headers.ContentSecurityPolicy = SecurityHeaders.PagePolicy;
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Bytes(page.Content, page.ContentType);
    }

    private static IResult Serve(HttpContext http, WebAppFile? file)
    {
        if (file is null)
        {
            return Problems.NotFound();
        }

        http.Response.Headers.CacheControl = file.Immutable ? "public, max-age=31536000, immutable" : "no-cache";
        return TypedResults.Bytes(file.Content, file.ContentType, entityTag: file.Tag);
    }

    /// <summary>
    /// Reads the build during the start-up validation and keeps it: the files that were checked are the files served. An
    /// unusable folder is reported as a start-up refusal that names the setting.
    /// </summary>
    private sealed class WebAppBuild : IValidateOptions<WebAppOptions>
    {
        private readonly IHostEnvironment _environment;

        private WebAppFiles? _files;

        public WebAppBuild(IHostEnvironment environment)
        {
            _environment = environment;
        }

        public WebAppFiles Files => _files ?? throw new InvalidOperationException("The web build is read when the host starts.");

        public ValidateOptionsResult Validate(string? name, WebAppOptions options)
        {
            if (_files is not null)
            {
                return ValidateOptionsResult.Success;
            }

            try
            {
                _files = string.IsNullOrWhiteSpace(options.Path)
                    ? WebAppFiles.None
                    : WebAppFiles.Load(Path.GetFullPath(options.Path, _environment.ContentRootPath));
                return ValidateOptionsResult.Success;
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                return ValidateOptionsResult.Fail(
                    WebAppOptions.Section + ":Path is not a complete web build: " + exception.Message
                    + ". Build the web app, or remove the setting to serve the API only.");
            }
        }
    }
}
