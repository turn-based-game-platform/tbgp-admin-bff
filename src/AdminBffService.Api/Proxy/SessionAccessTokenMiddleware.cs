using TurnBasedGame.AdminBffService.Api.Auth;

namespace TurnBasedGame.AdminBffService.Api.Proxy;

/// <summary>
/// The first step of the proxy pipeline: obtains the session's access token (silently refreshed when near
/// expiry) before YARP forwards the request; <see cref="TokenPropagationTransform"/> then attaches it. It runs
/// here and not inside the transform because YARP turns any exception thrown by a transform into a bare 502 —
/// here a failure flows through the platform error middleware like anywhere else (an unreachable Identity
/// Service → 502 <c>General.UpstreamFailure</c>, a failing session store → its typed error). The default
/// authorization policy guarantees an admin session; when the Identity Service no longer accepts its refresh
/// token the session is dead: it is deleted, the cookie cleared and the request answered 401 without being
/// proxied.
/// </summary>
public sealed class SessionAccessTokenMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITokenService tokenService, ISessionStore sessionStore)
    {
        var session = context.GetBffSession()
            ?? throw new InvalidOperationException(
                "A request reached the proxy without a BFF session; the default authorization policy must require one.");

        var accessToken = await tokenService.GetFreshAccessTokenAsync(session, context.RequestAborted);
        if (accessToken is null)
        {
            await sessionStore.DeleteAsync(session.SessionId, context.RequestAborted);
            context.Response.Cookies.Delete(AuthEndpoints.SessionCookieName);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        context.SetBffAccessToken(accessToken);
        await next(context);
    }
}
