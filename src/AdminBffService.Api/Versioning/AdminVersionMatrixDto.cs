using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Api.Versioning;

/// <summary>
/// Composite admin "systems" matrix (spec §6.3): each downstream service's reported
/// version AND health, plus a degraded flag and the services that did not answer at all.
/// The admin BFF's own version is served separately at its <c>/version</c> endpoint.
/// </summary>
public sealed record AdminVersionMatrixDto(
    IReadOnlyList<ServiceStatusDto> Services,
    bool Degraded,
    IReadOnlyList<string> UnavailableServices);

/// <summary>
/// One service's status: its version from <c>/version</c> (<c>null</c> if that did not
/// answer — the service is then listed in <see cref="AdminVersionMatrixDto.UnavailableServices"/>),
/// and its health from the <c>/ready</c> readiness probe: <c>"healthy"</c> (200),
/// <c>"unhealthy"</c> (reachable but dependencies failing), or <c>"unreachable"</c>.
/// </summary>
public sealed record ServiceStatusDto(string Service, PlatformVersionInfo? Version, string Health);
