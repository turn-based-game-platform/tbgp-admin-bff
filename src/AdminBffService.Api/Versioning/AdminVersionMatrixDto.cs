using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Api.Versioning;

/// <summary>
/// Composite admin "systems" matrix (spec §6.3): the <see cref="Platform"/> release version (the
/// product "bundle") plus every deployable component's own reported version AND health — the four
/// backend services and the user BFF (fanned out over HTTP) and the admin BFF itself (read
/// in-process) — a degraded flag, and the components that did not answer at all. The platform
/// version is NOT any single component's version.
/// </summary>
public sealed record AdminVersionMatrixDto(
    string Platform,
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
