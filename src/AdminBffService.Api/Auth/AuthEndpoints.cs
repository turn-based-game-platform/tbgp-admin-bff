using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Client.AspNetCore;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// BFF authentication endpoints: login (challenge), signin-oidc (callback that
/// stores tokens in Redis and issues the session cookie), and logout (deletes the
/// Redis session + revokes the refresh token + clears the cookie).
/// </summary>
public static class AuthEndpoints
{
    public const string SessionCookieName = "tbgp.admin.session";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/login", Login).AllowAnonymous();
        app.MapGet("/signin-oidc", SignInOidc).AllowAnonymous();
        app.MapPost("/logout", Logout).AllowAnonymous();

        return app;
    }

    /// <summary>
    /// Starts the Authorization Code + PKCE flow by challenging the OpenIddict
    /// client, which redirects the browser to the Identity Service authorize endpoint.
    /// </summary>
    private static IResult Login(HttpContext httpContext)
    {
        return Results.Challenge(
            new AuthenticationProperties { RedirectUri = "/" },
            [OpenIddictClientAspNetCoreDefaults.AuthenticationScheme]);
    }

    /// <summary>
    /// OAuth callback. OpenIddict has already validated the authorization response
    /// and exchanged the code for tokens. We read the tokens, persist them in Redis
    /// under the hash of a new random secret, and set that secret as the HttpOnly session cookie.
    /// </summary>
    private static async Task<IResult> SignInOidc(
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptions<AdminBffOptions> settings,
        TimeProvider clock,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var result = await httpContext.AuthenticateAsync(
            OpenIddictClientAspNetCoreDefaults.AuthenticationScheme);

        if (result?.Principal is not { Identity.IsAuthenticated: true })
        {
            return Results.Redirect("/login");
        }

        var tokens = result.Properties?.GetTokens().ToList() ?? [];
        var accessToken = tokens.FirstOrDefault(t => t.Name == OpenIddictClientAspNetCoreConstants.Tokens.BackchannelAccessToken)?.Value;
        var refreshToken = tokens.FirstOrDefault(t => t.Name == OpenIddictClientAspNetCoreConstants.Tokens.RefreshToken)?.Value;

        if (accessToken is null || refreshToken is null)
        {
            return Results.Redirect("/login");
        }

        var userId = result.Principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? result.Principal.FindFirstValue(OpenIddictConstants.Claims.Subject)
            ?? string.Empty;

        var secret = SessionSecret.Create();
        var session = new BffSession
        {
            SessionId = Guid.CreateVersion7().ToString("N"),
            StoreKey = SessionSecret.StoreKeyOf(secret),
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            AccessTokenExpiresAtUtc = AccessTokenExpiry(tokens, clock.GetUtcNow()),
            UserId = userId
        };

        await sessionStore.SaveAsync(session, ct);

        httpContext.Response.Cookies.Append(
            SessionCookieName,
            secret,
            new CookieOptions
            {
                HttpOnly = true,
                // Secure whenever the BFF's public address is https; a local one over plain http cannot carry it.
                Secure = settings.Value.IsPublicAddressHttps,
                SameSite = SameSiteMode.Strict,
                Path = "/"
            });

        var logger = loggerFactory.CreateLogger(typeof(AuthEndpoints));
        BffLog.SignedIn(logger, session.UserId, session.SessionId);

        return Results.Redirect("/");
    }

    /// <summary>
    /// When the access token of the exchange expires, from the token response's <c>expires_in</c>. Not the
    /// ticket's <c>ExpiresUtc</c>: that is the expiry of OpenIddict's state token, 15 minutes from the challenge.
    /// </summary>
    private static DateTimeOffset AccessTokenExpiry(List<AuthenticationToken> tokens, DateTimeOffset now)
    {
        var expiry = tokens
            .FirstOrDefault(t => t.Name == OpenIddictClientAspNetCoreConstants.Tokens.BackchannelAccessTokenExpirationDate)?.Value;

        return expiry is null
            ? now.AddMinutes(5)
            : DateTimeOffset.Parse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    }

    /// <summary>
    /// Logout: delete the Redis session and clear the session cookie, then revoke the refresh token at the
    /// Identity Service. The session goes first, so the admin is signed out here even when the
    /// Identity Service cannot be reached; the revocation is best effort.
    /// </summary>
    private static async Task<IResult> Logout(
        HttpContext httpContext,
        ISessionStore sessionStore,
        ITokenService tokenService,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var secret = httpContext.Request.Cookies[SessionCookieName];
        httpContext.Response.Cookies.Delete(SessionCookieName);
        if (secret is null)
        {
            return Results.Ok();
        }

        var storeKey = SessionSecret.StoreKeyOf(secret);
        var session = await sessionStore.GetAsync(storeKey, ct);
        await sessionStore.DeleteAsync(storeKey, ct);
        if (session is not null)
        {
            var logger = loggerFactory.CreateLogger(typeof(AuthEndpoints));
            BffLog.SignedOut(logger, session.SessionId);
            await tokenService.RevokeAsync(session, ct);
        }

        return Results.Ok();
    }
}
