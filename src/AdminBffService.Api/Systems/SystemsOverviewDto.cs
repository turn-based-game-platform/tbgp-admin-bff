using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Api.Systems;

/// <summary>
/// The systems overview: the platform release version (the product bundle — not any single
/// component's version) and every deployable component's own version and readiness. <see cref="Degraded"/> is
/// set when any component is not <see cref="ComponentHealth.Ready"/>.
/// </summary>
public sealed record SystemsOverviewDto(
    string PlatformVersion,
    IReadOnlyList<ComponentStatusDto> Components,
    bool Degraded);

/// <summary>
/// One component: its build version from <c>/version</c> (<c>null</c> when that did not answer), its readiness
/// from <c>/ready</c>, and the readiness checks the component reported (empty when it did not report any).
/// </summary>
public sealed record ComponentStatusDto(
    string Name,
    PlatformVersionInfo? Version,
    ComponentHealth Health,
    IReadOnlyList<ReadinessCheck> Checks);

/// <summary>What a component's <c>/ready</c> said.</summary>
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
