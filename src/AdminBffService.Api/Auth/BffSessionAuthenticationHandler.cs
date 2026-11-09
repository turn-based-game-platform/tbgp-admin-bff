using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// The BFF's own authentication scheme and the default one: the secret in the session cookie finds a server-side
/// session in Redis (<see cref="SessionSecret"/>), and a live session becomes the request's principal — the subject (the player id) and the
/// <c>scope</c> claims of the session's access token, so the platform's admin requirement decides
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
        var secret = Request.Cookies[AuthEndpoints.SessionCookieName];
        if (string.IsNullOrEmpty(secret))
        {
            return AuthenticateResult.NoResult();
        }

        var session = await sessionStore.GetAsync(SessionSecret.StoreKeyOf(secret), Context.RequestAborted);
        if (session is null)
        {
            return AuthenticateResult.NoResult();
        }

        Context.SetBffSession(session);

        var claims = new List<Claim> { new(OpenIddictConstants.Claims.Subject, session.UserId) };
        claims.AddRange(ScopeClaimsOf(session.AccessToken));

        var identity = new ClaimsIdentity(
            claims,
            SchemeName,
            OpenIddictConstants.Claims.Subject,
            OpenIddictConstants.Claims.Role);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    /// <summary>
    /// The <c>scope</c> claims of the access token as it carries them; the platform reads either form, one
    /// space-delimited claim or one claim per scope (<c>HasScope</c>). The token is read, not validated: it came
    /// from the Identity Service over the back channel and never left the server-side session store. A token that
    /// cannot be read grants no scope.
    /// </summary>
    private static IEnumerable<Claim> ScopeClaimsOf(string accessToken)
    {
        var handler = new JsonWebTokenHandler();
        return handler.CanReadToken(accessToken)
            ? handler.ReadJsonWebToken(accessToken).Claims.Where(claim => claim.Type == OpenIddictConstants.Claims.Scope)
            : [];
    }
}
