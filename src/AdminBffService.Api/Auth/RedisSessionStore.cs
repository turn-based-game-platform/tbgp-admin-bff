using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// Redis-backed session store using <see cref="IDistributedCache"/>. Sessions use
/// sliding expiration (blueprint §12.2): each read/write refreshes the TTL, so an
/// idle user is logged out after the configured duration. Sessions are serialized with the platform JSON
/// policy (the injected <see cref="JsonSerializerOptions"/> from <c>AddPlatformJson</c>).
/// </summary>
public sealed class RedisSessionStore(
    IDistributedCache cache,
    IOptions<AdminBffOptions> options,
    JsonSerializerOptions jsonOptions) : ISessionStore
{
    private DistributedCacheEntryOptions CacheOptions => new()
    {
        SlidingExpiration = options.Value.SessionSlidingExpiration
    };

    public async Task<BffSession?> GetAsync(string sessionId, CancellationToken ct = default)
    {
        var json = await cache.GetStringAsync(Key(sessionId), ct);
        return json is null ? null : JsonSerializer.Deserialize<BffSession>(json, jsonOptions);
    }

    public async Task SaveAsync(BffSession session, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(session, jsonOptions);
        await cache.SetStringAsync(Key(session.SessionId), json, CacheOptions, ct);
    }

    public async Task DeleteAsync(string sessionId, CancellationToken ct = default)
    {
        await cache.RemoveAsync(Key(sessionId), ct);
    }

    private static string Key(string sessionId) => $"admin-bff:session:{sessionId}";
}
