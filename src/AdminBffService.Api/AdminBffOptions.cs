namespace TurnBasedGame.AdminBffService.Api;

/// <summary>
/// The addresses of the components behind the proxy and in the systems overview, inside the deployment's network — the
/// <c>Bff</c> section, whose sign-in and session keys the platform's BFF package reads itself; checked at start by
/// <see cref="AdminBffOptionsValidator"/>.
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
}
