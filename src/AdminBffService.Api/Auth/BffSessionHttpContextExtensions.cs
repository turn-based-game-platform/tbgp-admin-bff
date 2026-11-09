namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Carries what one request learned about its BFF session to the code that needs it later in the same
/// request: the session <see cref="BffSessionAuthenticationHandler"/> loaded, and the access token the proxy
/// obtained for it.
/// </summary>
public static class BffSessionHttpContextExtensions
{
    private static readonly object SessionKey = new();
    private static readonly object AccessTokenKey = new();

    public static void SetBffSession(this HttpContext httpContext, BffSession session)
        => httpContext.Items[SessionKey] = session;

    public static BffSession? GetBffSession(this HttpContext httpContext)
        => httpContext.Items.TryGetValue(SessionKey, out var session) ? session as BffSession : null;

    public static void SetBffAccessToken(this HttpContext httpContext, string accessToken)
        => httpContext.Items[AccessTokenKey] = accessToken;

    public static string? GetBffAccessToken(this HttpContext httpContext)
        => httpContext.Items.TryGetValue(AccessTokenKey, out var token) ? token as string : null;
}
