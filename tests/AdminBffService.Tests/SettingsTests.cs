using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Platform.Shared.Bff;
using Platform.Shared.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The committed settings hold only the BFF's behaviour — the session's lifetimes among it: the components behind it, the
/// identity provider, its own public address, its client secret, Redis, Seq and what it shows a developer (the API
/// document, the stacks) are the deployment's environment, which comes from its environment file, and the platform's
/// version is the release's, which its compose file gives.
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
                "Bff:SessionAbsoluteExpiration",
                "Bff:SessionCheckInterval",
                "Bff:RefreshWindow",
                "Serilog:WriteTo:Console")
            .ShouldBeNone();
    }

    // An hour without the admin's own request ends the session, and eight hours from its sign-in end it however it is
    // used; a hub's connection checks every minute that its session lives.
    [Test]
    public void TheSession_ShouldIdleAnHourAtMost_AndLiveEightHoursAtMost()
    {
        var session = TestEnvironment.Bff.Services.GetRequiredService<IOptions<BffOptions>>().Value;

        session.SessionSlidingExpiration.Should().Be(TimeSpan.FromHours(1));
        session.SessionAbsoluteExpiration.Should().Be(TimeSpan.FromHours(8));
        session.SessionCheckInterval.Should().Be(TimeSpan.FromMinutes(1));
    }
}
