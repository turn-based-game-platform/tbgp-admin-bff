namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Server-side BFF session stored in Redis. The browser only ever sees the
/// <see cref="SessionId"/> in an HttpOnly cookie; the OAuth tokens never leave
/// the BFF (blueprint §12.1-12.2).
/// </summary>
public sealed record BffSession
{
    /// <summary>Random session identifier (also the Redis key).</summary>
    public required string SessionId { get; init; }

    /// <summary>OAuth access token propagated downstream as Bearer.</summary>
    public required string AccessToken { get; init; }

    /// <summary>OAuth refresh token used for silent refresh.</summary>
    public required string RefreshToken { get; init; }

    /// <summary>UTC instant when the access token expires.</summary>
    public required DateTimeOffset AccessTokenExpiresAtUtc { get; init; }

    /// <summary>UTC instant when the refresh token expires (absolute re-login deadline).</summary>
    public required DateTimeOffset RefreshTokenExpiresAtUtc { get; init; }

    /// <summary>Authenticated user id (sub claim).</summary>
    public required string UserId { get; init; }
}
