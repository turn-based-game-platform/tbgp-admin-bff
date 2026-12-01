using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The build stamps the commit it was built from into the informational version <c>/version</c> reports — read from the
/// assembly itself: the entry assembly of a test host is the test runner.
/// </summary>
[TestFixture]
public sealed class VersionTests
{
    [Test]
    public void TheBuild_ShouldNameTheCommitItWasBuiltFrom()
    {
        var version = PlatformVersionInfo.FromAssembly(typeof(Program).Assembly, serviceName: null, environment: "Testing");

        version.Commit.Should().MatchRegex("^[0-9a-f]{40}$", "the build stamps the commit as <version>+<sha>");
    }
}
