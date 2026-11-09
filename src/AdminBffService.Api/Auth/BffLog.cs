namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// The sign-in milestones and the token client's warning, source-generated. A line names the session by its own id,
/// which opens nothing, and never carries the cookie's secret or a token. Who acted is the request's <c>UserId</c>,
/// added by the platform's enricher; at sign-in no principal exists yet, so that line names the account itself.
/// </summary>
public static partial class BffLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Account {UserId} signed in, session {SessionId}")]
    public static partial void SignedIn(ILogger logger, string userId, string sessionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Session {SessionId} signed out")]
    public static partial void SignedOut(ILogger logger, string sessionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Session {SessionId} ended: the Identity Service rejected its refresh token")]
    public static partial void SessionClosed(ILogger logger, string sessionId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not revoke the refresh token of session {SessionId}")]
    public static partial void RevocationFailed(ILogger logger, Exception exception, string sessionId);
}
