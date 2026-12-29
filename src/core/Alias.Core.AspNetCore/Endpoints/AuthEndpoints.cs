using System.Buffers;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Alias.Core.AspNetCore.Audit;
using Alias.Core.AspNetCore.Http;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Alias.Core.Audit;
using Alias.Core.Domain;
using Alias.Core.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Alias.Core.AspNetCore.Endpoints;

/// <summary>Login request body. Values are never logged, audited or echoed.</summary>
public sealed record LoginRequest(string? UserName, string? Password)
{
    /// <summary>
    /// Record printing (<c>ToString()</c>, debugger display, interpolated log text) shows neither value (T03 review R3-3):
    /// the password is secret, and the user name may be a mistyped password.
    /// </summary>
    public override string ToString() => "LoginRequest { UserName = [redacted], Password = [redacted] }";
}

/// <summary>Response of <c>GET /auth/me</c>.</summary>
public sealed record MeResponse(MeUser User, IReadOnlyList<MeMembership> Memberships);

/// <summary>
/// The signed-in user. <c>UserName</c> is never null (review gate #2, G2-05): the Identity column accepts null, but sign-in is by
/// user name. The id, used in its place as in the session and the audit trail, is only a safeguard.
/// </summary>
public sealed record MeUser(Guid Id, string UserName, string DisplayName);

/// <summary>One company the user is a member of, with the roles and the resulting permissions there.</summary>
public sealed record MeMembership(Guid CompanyId, string CompanyName, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions);

/// <summary>Response of <c>GET /auth/antiforgery</c>: the request token for <see cref="HeaderName"/>.</summary>
public sealed record AntiforgeryTokenResponse(string RequestToken, string HeaderName);

/// <summary>
/// Session endpoints (ADR-0005, M1 §4), mapped under the product's <c>/api/v1</c> group:
/// <c>POST auth/login</c> (the only anonymous API endpoint), <c>POST auth/logout</c>, <c>GET auth/me</c>,
/// <c>GET auth/antiforgery</c>.
/// </summary>
public static class AuthEndpoints
{
    private const int MaxUserNameLength = 256;

    private const int MaxPasswordLength = 1024;

    /// <summary>Largest accepted login body in bytes; larger bodies get 400 <c>validation-failed</c> (review T03-1).</summary>
    internal const int MaxLoginBodyBytes = 8 * 1024;

    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    public static IEndpointRouteBuilder MapAliasAuthEndpoints(this IEndpointRouteBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        var auth = api.MapGroup("/auth");

        // Anonymous and exempt from antiforgery: no session exists yet to bind a token to. Protected instead by the per-IP
        // and per-account rate limits, lockout, SameSite=Strict cookies and a JSON-only body.
        auth.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .DisableAntiforgery()
            .RequireRateLimiting(AliasSession.LoginRateLimitPolicy)
            .WithAuditAction(AuditActions.Login)
            .WithName("login")
            .WithTags("Auth")
            .WithMetadata(new JsonBodyMetadata(typeof(LoginRequest)))
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        auth.MapPost("/logout", LogoutAsync)
            .RequireAuthorization(AliasSession.AuthenticatedPolicy)
            .WithAuditAction(AuditActions.Logout)
            .WithName("logout")
            .WithTags("Auth")
            .Produces(StatusCodes.Status204NoContent);
        auth.MapGet("/me", MeAsync)
            .RequireAuthorization(AliasSession.AuthenticatedPolicy)
            .WithName("getMe")
            .WithTags("Auth")
            .Produces<MeResponse>();
        auth.MapGet("/antiforgery", Antiforgery)
            .RequireAuthorization(AliasSession.AuthenticatedPolicy)
            .WithName("getAntiforgeryToken")
            .WithTags("Auth")
            .Produces<AntiforgeryTokenResponse>();
        return api;
    }

    /// <summary>
    /// Every failure (unknown user, wrong password, locked out, disabled, no membership) is the same 401 problem; a password
    /// hash is verified on every path so the response time does not reveal which one.
    /// </summary>
    internal static async Task<IResult> LoginAsync(
        HttpContext http,
        UserManager<AliasUser> users,
        LoginTimingEqualizer timing,
        LoginAccountRateLimiter accountLimiter,
        CoreDbContext db,
        IAuditWriter audit,
        TimeProvider time)
    {
        // The body is read here rather than bound by the framework: a non-JSON request (cross-site form or text/plain post)
        // must reach this anonymous handler and get 415, not the framework's 415 endpoint, which carries no anonymous
        // marker and would be answered 401 by the fallback policy (review S-09). JSON is UTF-8 (RFC 8259): no charset or
        // utf-8 only, anything else is 415 (review L-1).
        if (!JsonBodyEndpointExtensions.IsUtf8Json(http.Request))
        {
            return Problems.UnsupportedMediaType();
        }

        var body = await ReadLoginBodyAsync(http.Request).ConfigureAwait(false);
        if (body is not { UserName: { Length: > 0 and <= MaxUserNameLength } userName, Password: { Length: > 0 and <= MaxPasswordLength } password })
        {
            return Problems.LoginInvalid();
        }

        var cancellationToken = http.RequestAborted;
        var normalizedName = users.NormalizeName(userName) ?? userName;
        using var lease = accountLimiter.Acquire(normalizedName);
        if (!lease.IsAcquired)
        {
            LoginRateLimiting.SetRetryAfter(http, lease);
            return Problems.TooManyRequests();
        }

        var user = await users.FindByNameAsync(userName).ConfigureAwait(false);
        if (user is null || user.IsDisabled)
        {
            timing.Verify(password);
            return await FailedAsync(audit, user, normalizedName).ConfigureAwait(false);
        }

        if (await users.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            // A locked-out account is refused without checking the password: equalise the time here.
            timing.Verify(password);
            return await FailedAsync(audit, user, normalizedName).ConfigureAwait(false);
        }

        if (!await users.CheckPasswordAsync(user, password).ConfigureAwait(false))
        {
            // Counted even under concurrency (reload + retry): 5 failures lock the account for 15 minutes. If the count
            // cannot be stored after the retries the answer is still the same generic 401.
            await IdentityUpdates.WithRetryAsync(db, user, users.AccessFailedAsync, cancellationToken).ConfigureAwait(false);
            return await FailedAsync(audit, user, normalizedName).ConfigureAwait(false);
        }

        if (!await db.Memberships.AsNoTracking().AnyAsync(m => m.UserId == user.Id, cancellationToken).ConfigureAwait(false))
        {
            return await FailedAsync(audit, user, normalizedName).ConfigureAwait(false);
        }

        if (await users.GetAccessFailedCountAsync(user).ConfigureAwait(false) > 0
            && !(await IdentityUpdates.WithRetryAsync(db, user, users.ResetAccessFailedCountAsync, cancellationToken).ConfigureAwait(false)).Succeeded)
        {
            return await FailedAsync(audit, user, normalizedName).ConfigureAwait(false);
        }

        var identity = new ClaimsIdentity(AliasSession.Scheme, AliasClaimTypes.UserName, roleType: null);
        identity.AddClaim(new Claim(AliasClaimTypes.UserId, user.Id.ToString("D")));
        identity.AddClaim(new Claim(AliasClaimTypes.UserName, user.UserName ?? user.Id.ToString("D")));
        identity.AddClaim(new Claim(AliasClaimTypes.SecurityStamp, await users.GetSecurityStampAsync(user).ConfigureAwait(false)));
        identity.AddClaim(new Claim(
            AliasClaimTypes.LoginAt,
            time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            ClaimValueTypes.Integer64));

        // Browser-session cookie (no Expires attribute); the ticket itself expires after 8 h idle / 12 h absolute.
        await http.SignInAsync(AliasSession.Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = false })
            .ConfigureAwait(false);
        await audit.AppendAsync(
                new AuditEntry(AuditActions.Login, AuditOutcomes.Success, user.Id, Actor(user), null, "user", user.Id.ToString("D")),
                cancellationToken)
            .ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Reads at most <see cref="MaxLoginBodyBytes"/> + 1 bytes into a pooled buffer, independent of the server's own body
    /// limit (review T03-1 / L-2): a declared length over the limit is refused before reading, an undeclared (chunked) body
    /// is refused as soon as it passes the limit. Null (answered 400 <c>validation-failed</c>) for an oversized body, a
    /// body read error (<see cref="IOException"/>, including <see cref="BadHttpRequestException"/>) or invalid JSON. Any
    /// other exception propagates to the exception handler (500, logged). The buffer holds the password: it is cleared
    /// when returned to the pool.
    /// </summary>
    private static async Task<LoginRequest?> ReadLoginBodyAsync(HttpRequest request)
    {
        if (request.ContentLength > MaxLoginBodyBytes)
        {
            return null;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(MaxLoginBodyBytes + 1);
        try
        {
            var length = 0;
            try
            {
                int read;
                while (length <= MaxLoginBodyBytes
                       && (read = await request.Body.ReadAsync(buffer.AsMemory(length, MaxLoginBodyBytes + 1 - length), request.HttpContext.RequestAborted).ConfigureAwait(false)) > 0)
                {
                    length += read;
                }
            }
            catch (IOException)
            {
                return null;
            }

            if (length > MaxLoginBodyBytes)
            {
                return null;
            }

            var json = buffer.AsSpan(0, length);
            if (json.StartsWith(Utf8ByteOrderMark))
            {
                json = json[Utf8ByteOrderMark.Length..];
            }

            var options = request.HttpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
            try
            {
                return JsonSerializer.Deserialize<LoginRequest>(json, options);
            }
            catch (JsonException)
            {
                return null;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Server-side invalidation: the security stamp changes, so every copy of the cookie is rejected.</summary>
    internal static async Task<IResult> LogoutAsync(
        HttpContext http,
        UserManager<AliasUser> users,
        CoreDbContext db,
        IUnitOfWork unitOfWork,
        IAuditWriter audit)
    {
        var cancellationToken = http.RequestAborted;
        var userId = http.User.FindUserId();
        var user = userId is null ? null : await users.FindByIdAsync(userId.Value.ToString("D")).ConfigureAwait(false);
        if (user is not null)
        {
            // Stamp update and audit row in one unit of work (an exception rolls it back when the scope ends).
            await unitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
            EnsureSucceeded(
                await IdentityUpdates.WithRetryAsync(db, user, users.UpdateSecurityStampAsync, cancellationToken).ConfigureAwait(false));
            await audit.AppendAsync(
                    new AuditEntry(AuditActions.Logout, AuditOutcomes.Success, user.Id, Actor(user), null, "user", user.Id.ToString("D")),
                    cancellationToken)
                .ConfigureAwait(false);
            await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        await http.SignOutAsync(AliasSession.Scheme).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    /// <summary>User, memberships, roles and permissions per company, read from the database on every request.</summary>
    internal static async Task<IResult> MeAsync(HttpContext http, CoreDbContext db)
    {
        var cancellationToken = http.RequestAborted;
        if (http.User.FindUserId() is not { } userId)
        {
            return Problems.Unauthenticated();
        }

        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.UserName, u.DisplayName })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (user is null)
        {
            return Problems.Unauthenticated();
        }

        var memberships = await (
                from membership in db.Memberships.AsNoTracking()
                join company in db.Companies.AsNoTracking() on membership.CompanyId equals company.Id
                where membership.UserId == userId
                select new { membership.Id, membership.CompanyId, company.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var roles = await (
                from membership in db.Memberships.AsNoTracking()
                join grant in db.MembershipRoles.AsNoTracking()
                    on new { membership.CompanyId, MembershipId = membership.Id } equals new { grant.CompanyId, grant.MembershipId }
                join role in db.Roles.AsNoTracking() on grant.RoleId equals role.Id
                where membership.UserId == userId
                select new { membership.CompanyId, role.Id, role.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var roleIds = roles.Select(r => r.Id).Distinct().ToList();
        var permissions = await db.RolePermissions.AsNoTracking()
            .Where(p => roleIds.Contains(p.RoleId))
            .Select(p => new { p.RoleId, p.Permission })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var result = memberships
            .OrderBy(m => m.Name, StringComparer.Ordinal)
            .Select(m =>
            {
                var companyRoles = roles.Where(r => r.CompanyId == m.CompanyId).ToList();
                var companyRoleIds = companyRoles.Select(r => r.Id).ToHashSet();
                return new MeMembership(
                    m.CompanyId,
                    m.Name,
                    companyRoles.Select(r => r.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
                    permissions.Where(p => companyRoleIds.Contains(p.RoleId))
                        .Select(p => p.Permission)
                        .Distinct(StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)
                        .ToList());
            })
            .ToList();
        return TypedResults.Ok(new MeResponse(new MeUser(user.Id, user.UserName ?? user.Id.ToString("D"), user.DisplayName), result));
    }

    /// <summary>Issues the antiforgery cookie token and returns the paired request token (bound to the signed-in user).</summary>
    internal static IResult Antiforgery(HttpContext http, IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(http);
        return TypedResults.Ok(new AntiforgeryTokenResponse(tokens.RequestToken!, AliasSession.AntiforgeryHeaderName));
    }

    internal static string Actor(AliasUser user) => user.UserName ?? user.Id.ToString("D");

    internal static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Identity update failed: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    private static async Task<IResult> FailedAsync(IAuditWriter audit, AliasUser? user, string normalizedName)
    {
        // The attempted name is not recorded (it may be a mistyped password); a known account is the object. Anonymous
        // denials are flood-controlled per client network; the submitted name is the flood subject (keyed hash, never
        // stored), for known and unknown names alike.
        await audit.AppendDenialAsync(
                new AuditEntry(
                    AuditActions.Login,
                    AuditOutcomes.Denied,
                    ActorId: null,
                    AuditActors.Anonymous,
                    CompanyId: null,
                    ObjectType: user is null ? null : "user",
                    ObjectId: user?.Id.ToString("D")),
                normalizedName)
            .ConfigureAwait(false);
        return Problems.LoginFailed();
    }
}
