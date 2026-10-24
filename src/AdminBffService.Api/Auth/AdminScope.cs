using System.IdentityModel.Tokens.Jwt;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Admin-scope guard for the BFF. The <c>platform.admin</c> scope lives in the downstream
/// access token (server-side Redis session), NOT in the cookie principal, so
/// <c>RequireAuthorization("platform.admin")</c> cannot see it. Proxied routes enforce it via
/// <see cref="Proxy.TokenPropagationTransform"/>; the first-party composite endpoints
/// (dashboard, version matrix) must call <see cref="ResolveAsync"/> explicitly.
/// </summary>
public static class AdminScope
{
    /// <summary>
    /// Resolves the session's fresh access token and checks the <c>platform.admin</c> scope.
    /// Returns the token on success, or an error result (401 no/invalid session, 403 non-admin).
    /// </summary>
    public static async Task<(string? Token, IResult? Error)> ResolveAsync(
        HttpContext http, ITokenService tokenService, CancellationToken ct)
    {
        var sessionId = http.Request.Cookies[AuthEndpoints.SessionCookieName];
        if (sessionId is null)
        {
            return (null, Results.Unauthorized());
        }

        var accessToken = await tokenService.GetFreshAccessTokenAsync(sessionId, ct);
        if (accessToken is null)
        {
            return (null, Results.Unauthorized());
        }

        if (!HasAdminScope(accessToken))
        {
            return (null, Results.StatusCode(StatusCodes.Status403Forbidden));
        }

        return (accessToken, null);
    }

    public static bool HasAdminScope(string accessToken)
    {
        var handler = new JwtSecurityTokenHandler();
        if (!handler.CanReadToken(accessToken))
        {
            return false;
        }

        var jwt = handler.ReadJwtToken(accessToken);
        // OpenIddict may emit the scope as a single space-delimited claim or as multiple
        // "scope" claims — check all of them.
        return jwt.Claims
            .Where(c => c.Type == "scope")
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains("platform.admin");
    }
}
