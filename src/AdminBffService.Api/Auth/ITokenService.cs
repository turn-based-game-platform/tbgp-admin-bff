namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// The token lifecycle of a BFF session: a fresh access token for the proxy (refreshed when near expiry) and
/// revocation on logout.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Returns a fresh access token for the session, refreshing it when it is near expiry. Returns null when
    /// the Identity Service no longer accepts the refresh token (revoked, expired, the user banned) — the
    /// session is dead and the user must sign in again. Throws <c>UpstreamException</c> when the Identity
    /// Service cannot be reached: the session itself is still valid.
    /// </summary>
    Task<string?> GetFreshAccessTokenAsync(BffSession session, CancellationToken ct = default);

    /// <summary>
    /// Revokes the session's refresh token at the Identity Service — best effort: a failure is logged, never
    /// thrown, because the session is already gone on the BFF side.
    /// </summary>
    Task RevokeAsync(BffSession session, CancellationToken ct = default);
}
