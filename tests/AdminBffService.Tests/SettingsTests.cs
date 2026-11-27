using Platform.Shared.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The committed settings hold only the BFF's behaviour: the components behind it, the identity provider, its own public
/// address, its client secret, Redis and Seq are the deployment's environment, which comes from its environment file,
/// and the platform's version is the release's, which its compose file gives.
/// </summary>
[TestFixture]
public sealed class SettingsTests
{
    [Test]
    public void TheCommittedSettings_ShouldHoldOnlyTheBffsBehaviour()
    {
        var settings = Path.Combine(TestContext.CurrentContext.TestDirectory, "appsettings.json");

        SettingsChecks.EnvironmentKeysIn(
                settings,
                "Logging",
                "AllowedHosts",
                "Messaging",
                "RateLimiting",
                "Bff:ClientId",
                "Bff:SessionSlidingExpiration",
                "Bff:RefreshWindow",
                "Serilog:WriteTo:Console")
            .ShouldBeNone();
    }
}
