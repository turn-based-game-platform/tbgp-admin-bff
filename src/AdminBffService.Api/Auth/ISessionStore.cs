namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Abstraction over the server-side session store (Redis). Keeps the token
/// lifecycle (get/refresh/delete) independent of the storage technology.
/// </summary>
public interface ISessionStore
{
    /// <summary>Retrieves a session by id, or null if missing/expired.</summary>
    Task<BffSession?> GetAsync(string sessionId, CancellationToken ct = default);

    /// <summary>Creates or replaces a session with a sliding expiration.</summary>
    Task SaveAsync(BffSession session, CancellationToken ct = default);

    /// <summary>Deletes a session (logout).</summary>
    Task DeleteAsync(string sessionId, CancellationToken ct = default);
}
