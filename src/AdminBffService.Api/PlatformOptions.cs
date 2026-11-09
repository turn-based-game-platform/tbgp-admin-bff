namespace TurnBasedGame.AdminBffService.Api;

/// <summary>
/// The platform release version (the product "bundle" version) this BFF reports in the systems
/// overview. Separate from the BFF's own build version served at <c>/version</c>: this is the
/// turn-based-game-platform release number, whose authoritative record is the platform BOM
/// (<c>release-train.md</c> in the architecture docs). Read from the "Platform" configuration
/// section; set per deploy (pre-CD it is maintained by hand, matching the BOM).
/// </summary>
public sealed class PlatformOptions
{
    public const string SectionName = "Platform";

    /// <summary>The platform release version (e.g. "0.2.0") — not any single service's version. Required.</summary>
    public string Version { get; init; } = string.Empty;
}
