using System.IdentityModel.Tokens.Jwt;
using TurnBasedGame.AdminBffService.Api.Auth;
using Yarp.ReverseProxy.Transforms;

namespace TurnBasedGame.AdminBffService.Api.Proxy;

/// <summary>
/// YARP transform that (1) enforces the <c>platform.admin</c> scope on the access
/// token before proxying (defense-in-depth — the downstream services also enforce
/// it, but the BFF must not forward non-admin traffic), and (2) attaches the Bearer
/// access token to the downstream request.
/// </summary>
public sealed class TokenPropagationTransform(ITokenService tokenService) : RequestTransform
{
    public override async ValueTask ApplyAsync(RequestTransformContext context)
    {
        var sessionId = context.HttpContext.Request.Cookies[AuthEndpoints.SessionCookieName];
        if (sessionId is null)
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var accessToken = await tokenService.GetFreshAccessTokenAsync(
            sessionId, context.HttpContext.RequestAborted);

        if (accessToken is null)
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (!HasAdminScope(accessToken))
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        context.ProxyRequest.Headers.Authorization = new("Bearer", accessToken);
    }

    private static bool HasAdminScope(string accessToken)
    {
        var handler = new JwtSecurityTokenHandler();
        if (!handler.CanReadToken(accessToken))
        {
            return false;
        }

        var jwt = handler.ReadJwtToken(accessToken);
        var scope = jwt.Claims.FirstOrDefault(c => c.Type == "scope")?.Value;
        return !string.IsNullOrEmpty(scope) && scope.Split(' ').Contains("platform.admin");
    }
}