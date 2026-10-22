using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Client;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Token lifecycle: silent refresh (when the access token nears expiry) and
/// revocation (logout). Uses the OpenIddict client service to talk to the
/// Identity Service token/revocation endpoints.
/// </summary>
public sealed class TokenService(
    OpenIddictClientService clientService,
    ISessionStore sessionStore,
    IOptions<AdminBffOptions> options) : ITokenService
{
    // Per-session locks guard against the refresh-token rotation race: two parallel
    // requests with an expiring access token must not both refresh (OpenIddict
    // refresh tokens are single-use; a double refresh invalidates one of them).
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    /// <summary>
    /// Returns a fresh access token, refreshing it via the refresh token when it is
    /// within the configured refresh window of expiry. Persists the rotated tokens
    /// back to the session store. Returns null if the session is gone or the refresh
    /// token is no longer valid (re-login required).
    /// </summary>
    public async Task<string?> GetFreshAccessTokenAsync(string sessionId, CancellationToken ct = default)
    {
        var session = await sessionStore.GetAsync(sessionId, ct);
        if (session is null)
        {
            return null;
        }

        if (session.AccessTokenExpiresAtUtc > DateTimeOffset.UtcNow.Add(options.Value.RefreshWindow))
        {
            return session.AccessToken;
        }

        var gate = Locks.GetOrAdd(sessionId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            // Re-read inside the lock: another request may have already refreshed.
            session = await sessionStore.GetAsync(sessionId, ct);
            if (session is null)
            {
                return null;
            }

            if (session.AccessTokenExpiresAtUtc > DateTimeOffset.UtcNow.Add(options.Value.RefreshWindow))
            {
                return session.AccessToken;
            }

            var refreshed = await RefreshAsync(session, ct);
            if (refreshed is null)
            {
                return null;
            }

            await sessionStore.SaveAsync(refreshed, ct);
            return refreshed.AccessToken;
        }
        finally
        {
            gate.Release();
            if (gate.CurrentCount == 1)
            {
                Locks.TryRemove(sessionId, out _);
            }
        }
    }

    /// <summary>
    /// Refreshes the access token using the stored refresh token. Returns a new
    /// session snapshot, or null if the refresh token is no longer valid (re-login).
    /// </summary>
    private async Task<BffSession?> RefreshAsync(BffSession session, CancellationToken ct = default)
    {
        var result = await clientService.AuthenticateWithRefreshTokenAsync(new()
        {
            RefreshToken = session.RefreshToken,
            CancellationToken = ct
        });

        if (result.RefreshToken is null || result.AccessToken is null)
        {
            return null;
        }

        return session with
        {
            AccessToken = result.AccessToken,
            RefreshToken = result.RefreshToken,
            AccessTokenExpiresAtUtc = result.AccessTokenExpirationDate ?? DateTimeOffset.UtcNow.AddMinutes(5)
        };
    }

    /// <summary>
    /// Revokes the refresh token at the Identity Service (RFC 7009). Best-effort —
    /// the Redis session is deleted regardless of the revocation outcome.
    /// </summary>
    public async Task RevokeAsync(BffSession session, CancellationToken ct = default)
    {
        await clientService.RevokeTokenAsync(new()
        {
            Token = session.RefreshToken,
            TokenTypeHint = OpenIddictConstants.TokenTypeHints.RefreshToken,
            CancellationToken = ct
        });
    }
}
