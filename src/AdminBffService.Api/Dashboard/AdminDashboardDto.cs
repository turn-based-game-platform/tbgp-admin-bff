namespace TurnBasedGame.AdminBffService.Api.Dashboard;

/// <summary>
/// Composite admin dashboard payload assembled by the BFF from parallel downstream
/// calls (spec §6.3). Includes a degraded flag and the list of unavailable services
/// so the frontend can render soft fallbacks (blueprint §16.3).
/// </summary>
public sealed record AdminDashboardDto(
    object? Players,
    object? Sessions,
    bool Degraded,
    IReadOnlyList<string> UnavailableServices);
