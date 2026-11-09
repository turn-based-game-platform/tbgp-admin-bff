namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Server-side BFF session stored in Redis. The browser only ever holds a random secret in an HttpOnly cookie
/// (<see cref="SessionSecret"/>); the OAuth tokens never leave the BFF (blueprint §12.1-12.2).
/// </summary>
public sealed record BffSession
{
    /// <summary>The session's own id (a UUIDv7), the value the logs carry: it opens nothing.</summary>
    public required string SessionId { get; init; }

    /// <summary>The session's key in Redis: the SHA-256 of the cookie's secret.</summary>
    public required string StoreKey { get; init; }

    /// <summary>OAuth access token propagated downstream as Bearer.</summary>
    public required string AccessToken { get; init; }

    /// <summary>OAuth refresh token used for silent refresh.</summary>
    public required string RefreshToken { get; init; }

    /// <summary>UTC instant when the access token expires.</summary>
    public required DateTimeOffset AccessTokenExpiresAtUtc { get; init; }

    /// <summary>Authenticated user id (sub claim).</summary>
    public required string UserId { get; init; }
}
