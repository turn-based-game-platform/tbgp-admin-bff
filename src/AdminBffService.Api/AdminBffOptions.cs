namespace TurnBasedGame.AdminBffService.Api;

/// <summary>
/// Strongly-typed BFF configuration (downstream service addresses, auth, session).
/// Read from the "Bff" configuration section — no hardcoded URLs in code; checked at start
/// by <see cref="AdminBffOptionsValidator"/>.
/// </summary>
public sealed class AdminBffOptions
{
    public const string SectionName = "Bff";

    public required string IdentityUrl { get; init; }
    public required string ChatUrl { get; init; }
    public required string GameUrl { get; init; }
    public required string NotificationUrl { get; init; }

    /// <summary>The user BFF's base address — one of the components of the systems overview. The admin BFF
    /// reports its own state in-process, not via this.</summary>
    public required string UserBffUrl { get; init; }

    public required string Authority { get; init; }
    public required string ClientId { get; init; }
    public required string ClientSecret { get; init; }
    public required string RedirectUri { get; init; }

    /// <summary>Sliding expiration for the Redis session.</summary>
    public TimeSpan SessionSlidingExpiration { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Refresh the access token when it is within this window of expiry.</summary>
    public TimeSpan RefreshWindow { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Whether the BFF's public address — where the identity provider sends the browser back, <see cref="RedirectUri"/> —
    /// is https: its cookies are then <c>Secure</c> and its sign-in takes only https requests. A local address over plain
    /// http (the local stack) lifts both.
    /// </summary>
    public bool IsPublicAddressHttps =>
        Uri.TryCreate(RedirectUri, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps;
}
