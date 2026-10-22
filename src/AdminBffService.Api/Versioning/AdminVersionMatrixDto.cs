using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Api.Versioning;

/// <summary>
/// Composite admin version matrix (spec §6.3): each downstream service's reported
/// version, plus a degraded flag and the services that did not answer. The admin BFF's
/// own version is served separately at its <c>/version</c> endpoint.
/// </summary>
public sealed record AdminVersionMatrixDto(
    IReadOnlyList<ServiceVersionDto> Services,
    bool Degraded,
    IReadOnlyList<string> UnavailableServices);

/// <summary>
/// One service's version as reported by its <c>/version</c>, or <c>null</c> when the
/// service did not answer in time (listed in <see cref="AdminVersionMatrixDto.UnavailableServices"/>).
/// </summary>
public sealed record ServiceVersionDto(string Service, PlatformVersionInfo? Version);
