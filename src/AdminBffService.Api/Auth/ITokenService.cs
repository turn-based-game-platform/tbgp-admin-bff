namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Abstraction over the token lifecycle (fresh access token + revocation), so the
/// proxy transform and dashboard can be unit-tested without the OpenIddict client.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Returns a fresh access token for the session, refreshing it when near expiry.
    /// Returns null if the session is gone or the refresh token is invalid.
    /// </summary>
    Task<string?> GetFreshAccessTokenAsync(string sessionId, CancellationToken ct = default);

    /// <summary>Revokes the refresh token at the Identity Service.</summary>
    Task RevokeAsync(BffSession session, CancellationToken ct = default);
}
