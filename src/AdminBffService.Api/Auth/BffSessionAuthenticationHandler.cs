using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// The BFF's own authentication scheme and the default one: the session cookie names a server-side session
/// in Redis, and a live session becomes the request's principal — the subject (the player id) and one
/// <c>scope</c> claim per scope of the session's access token, so the platform's admin requirement decides
/// on the same scopes the services check. No cookie or no session → no result, so the default authorization
/// policy answers 401 before any endpoint or proxy route runs. A failing session store is not swallowed: it
/// surfaces through the platform error middleware as a typed error. The loaded session rides on the request
/// (<see cref="BffSessionHttpContextExtensions"/>), so the proxy does not read it from Redis a second time.
/// </summary>
public sealed class BffSessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ISessionStore sessionStore)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "BffSession";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var sessionId = Request.Cookies[AuthEndpoints.SessionCookieName];
        if (string.IsNullOrEmpty(sessionId))
        {
            return AuthenticateResult.NoResult();
        }

        var session = await sessionStore.GetAsync(sessionId, Context.RequestAborted);
        if (session is null)
        {
            return AuthenticateResult.NoResult();
        }

        Context.SetBffSession(session);

        var claims = new List<Claim> { new(OpenIddictConstants.Claims.Subject, session.UserId) };
        claims.AddRange(ScopesOf(session.AccessToken).Select(scope => new Claim(OpenIddictConstants.Claims.Scope, scope)));

        var identity = new ClaimsIdentity(
            claims,
            SchemeName,
            OpenIddictConstants.Claims.Subject,
            OpenIddictConstants.Claims.Role);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    /// <summary>
    /// The scopes the access token was issued with — one space-delimited <c>scope</c> claim or several of them.
    /// The token is read, not validated: it came from the Identity Service over the back channel and never left
    /// the server-side session store. A token that cannot be read grants no scope.
    /// </summary>
    private static IEnumerable<string> ScopesOf(string accessToken)
    {
        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(accessToken))
        {
            return [];
        }

        return handler.ReadJsonWebToken(accessToken).Claims
            .Where(claim => claim.Type == OpenIddictConstants.Claims.Scope)
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.Ordinal);
    }
}
