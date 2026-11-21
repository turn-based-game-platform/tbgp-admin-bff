namespace TurnBasedGame.AdminBffService.Api;

/// <summary>
/// The platform release version (the product "bundle" version) this BFF reports in the systems
/// overview. Separate from the BFF's own build version served at <c>/version</c>: this is the
/// turn-based-game-platform release number. It belongs to the release, not to this BFF: the platform's compose file
/// gives it (<c>Platform__Version</c>), the local stack gives <c>local</c>, and the committed settings hold none.
/// </summary>
public sealed class PlatformOptions
{
    public const string SectionName = "Platform";

    /// <summary>The platform release version (e.g. "0.2.0") — not any single service's version. Required.</summary>
    public string Version { get; init; } = string.Empty;
}
