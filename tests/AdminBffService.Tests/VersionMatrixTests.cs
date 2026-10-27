using Platform.Shared.Web;
using TurnBasedGame.AdminBffService.Api.Versioning;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// Unit tests for the admin version-matrix assembly: it carries the platform release version (the
/// bundle) alongside each component's own version, and flags/lists services that did not answer.
/// </summary>
[TestFixture]
public sealed class VersionMatrixTests
{
    [Test]
    public void BuildMatrix_carries_platform_version_and_flags_unavailable_services()
    {
        var services = new List<ServiceStatusDto>
        {
            new("identity-service", new PlatformVersionInfo("identity-service", "0.2.0", "abc1234", null, "Production"), "healthy"),
            new("chat-service", Version: null, Health: "unreachable")
        };

        var dto = VersionMatrixEndpoints.BuildMatrix("0.2.0", services);

        dto.Platform.Should().Be("0.2.0");
        dto.Degraded.Should().BeTrue();
        dto.UnavailableServices.Should().ContainSingle().Which.Should().Be("chat-service");
    }

    [Test]
    public void BuildSelfStatus_reports_the_admin_bff_in_process_as_healthy_with_a_version()
    {
        var self = VersionMatrixEndpoints.BuildSelfStatus("Production");

        self.Service.Should().Be("admin-bff");
        self.Health.Should().Be("healthy");
        self.Version.Should().NotBeNull();
        self.Version!.Service.Should().Be("admin-bff");
        self.Version.Environment.Should().Be("Production");
    }
}
