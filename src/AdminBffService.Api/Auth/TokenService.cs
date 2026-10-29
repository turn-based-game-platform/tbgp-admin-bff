using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Client;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Token lifecycle: silent refresh (when the access token nears expiry) and revocation (logout), through the
/// OpenIddict client against the Identity Service token and revocation endpoints.
/// </summary>
public sealed class TokenService(
    OpenIddictClientService clientService,
    ISessionStore sessionStore,
    IOptions<AdminBffOptions> options,
    ILogger<TokenService> logger) : ITokenService
{
    private const string IdentityDependency = "identity";

    // Per-session locks guard against the refresh-token rotation race: two parallel
    // requests with an expiring access token must not both refresh (OpenIddict
    // refresh tokens are single-use; a double refresh invalidates one of them).
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    public async Task<string?> GetFreshAccessTokenAsync(BffSession session, CancellationToken ct = default)
    {
        if (IsFresh(session))
        {
            return session.AccessToken;
        }

        var gate = Locks.GetOrAdd(session.SessionId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            // Re-read inside the lock: another request may have already refreshed.
            var current = await sessionStore.GetAsync(session.SessionId, ct);
            if (current is null)
            {
                return null;
            }

            if (IsFresh(current))
            {
                return current.AccessToken;
            }

            var refreshed = await RefreshAsync(current, ct);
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
                Locks.TryRemove(session.SessionId, out _);
            }
        }
    }

    public async Task RevokeAsync(BffSession session, CancellationToken ct = default)
    {
        try
        {
            await clientService.RevokeTokenAsync(new()
            {
                Token = session.RefreshToken,
                TokenTypeHint = OpenIddictConstants.TokenTypeHints.RefreshToken,
                CancellationToken = ct
            });
        }
        catch (Exception ex) when (ex is OpenIddictExceptions.ProtocolException or HttpRequestException)
        {
            // Best effort (RFC 7009): the session is already deleted here; an unrevoked refresh token only
            // lives until it expires.
            logger.LogWarning(ex, "Could not revoke the refresh token of session {SessionId}", session.SessionId);
        }
    }

    private bool IsFresh(BffSession session)
        => session.AccessTokenExpiresAtUtc > DateTimeOffset.UtcNow.Add(options.Value.RefreshWindow);

    /// <summary>
    /// Refreshes the access token with the stored refresh token. Returns the new session snapshot, or null when
    /// the Identity Service rejects the refresh token (<c>invalid_grant</c>: re-login required). Any other
    /// failure means the Identity Service could not serve the request — an upstream failure, not a dead session.
    /// </summary>
    private async Task<BffSession?> RefreshAsync(BffSession session, CancellationToken ct)
    {
        try
        {
            var result = await clientService.AuthenticateWithRefreshTokenAsync(new()
            {
                RefreshToken = session.RefreshToken,
                CancellationToken = ct
            });

            return session with
            {
                AccessToken = result.AccessToken,
                RefreshToken = result.RefreshToken ?? session.RefreshToken,
                AccessTokenExpiresAtUtc = result.AccessTokenExpirationDate ?? DateTimeOffset.UtcNow.AddMinutes(5)
            };
        }
        catch (OpenIddictExceptions.ProtocolException ex) when (ex.Error == OpenIddictConstants.Errors.InvalidGrant)
        {
            logger.LogInformation("The refresh token of session {SessionId} was rejected ({Description})",
                session.SessionId, ex.ErrorDescription);
            return null;
        }
        catch (Exception ex) when (ex is OpenIddictExceptions.ProtocolException or HttpRequestException)
        {
            throw new UpstreamException(IdentityDependency, "The access token could not be refreshed.", ex);
        }
    }
}
