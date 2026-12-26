using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Alias.Core.AspNetCore.Security;

/// <summary>
/// Security headers of every response, errors included. Registered before the framework's own start-up filters, so it is the
/// outermost middleware: a request refused by host filtering gets the headers too. Headers are set when the response starts,
/// because the exception handler clears what was set before.
/// </summary>
internal sealed class SecurityHeaders : IStartupFilter
{
    /// <summary>
    /// Policy of the web app's entry page: files of this origin only. No exception is needed (T09a handover): React and Radix
    /// set styles through the DOM, which the policy does not restrict. The one style element Radix injects (scroll lock,
    /// react-remove-scroll) is blocked on purpose.
    /// </summary>
    public const string PagePolicy = "default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self'; "
        + "connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>Policy of every other response (JSON, static files, errors): nothing may load.</summary>
    public const string DefaultPolicy = "default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(static (context, following) =>
        {
            context.Response.OnStarting(
                static state =>
                {
                    Apply((HttpResponse)state);
                    return Task.CompletedTask;
                },
                context.Response);
            return following(context);
        });
        next(app);
    };

    private static void Apply(HttpResponse response)
    {
        var headers = response.Headers;
        headers.ContentSecurityPolicy = headers.ContentSecurityPolicy == PagePolicy ? PagePolicy : DefaultPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";

        // Runs after every other OnStarting callback, so an error never keeps the caching headers of the file it replaces.
        if (response.StatusCode >= StatusCodes.Status400BadRequest || headers.CacheControl.Count == 0)
        {
            headers.CacheControl = "no-store";
        }
    }
}
