using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Api.Systems;

/// <summary>
/// The systems overview: the platform's release and every deployable component's own version and readiness.
/// </summary>
/// <param name="PlatformVersion">The platform's release (the bundle of every component shipped together), not any one component's version.</param>
/// <param name="Components">Every component — the four services, the player app's BFF and this one.</param>
/// <param name="Degraded">Whether any component is other than <c>Ready</c>.</param>
public sealed record SystemsOverviewDto(
    string PlatformVersion,
    IReadOnlyList<ComponentStatusDto> Components,
    bool Degraded);

/// <summary>
/// One component of the platform, as its own probes report it.
/// </summary>
/// <param name="Name">The component's name (<c>chat-service</c>, <c>user-bff</c>).</param>
/// <param name="Version">Its build from <c>/version</c>; null when that did not answer.</param>
/// <param name="Health">What its <c>/ready</c> said.</param>
/// <param name="Checks">The readiness checks it reported; empty when it reported none.</param>
public sealed record ComponentStatusDto(
    string Name,
    PlatformVersionInfo? Version,
    ComponentHealth Health,
    IReadOnlyList<ReadinessCheck> Checks);

/// <summary>
/// What a component's <c>/ready</c> said: <c>Ready</c> — every dependency it checks serves; <c>Degraded</c> — a soft one
/// fails and it still serves; <c>Unready</c> — any other answer, a hard dependency failing; <c>Unreachable</c> — no
/// answer in time.
/// </summary>
public enum ComponentHealth
{
    /// <summary>200 — every dependency it checks is healthy.</summary>
    Ready,

    /// <summary>
    /// 200 <c>degraded</c> — a soft dependency (the message bus, its outbox, a Redis that is only a cache) is failing; it
    /// still serves.
    /// </summary>
    Degraded,

    /// <summary>Any other answer (503 when a hard dependency fails) — it does not serve.</summary>
    Unready,

    /// <summary>No answer in time.</summary>
    Unreachable
}
