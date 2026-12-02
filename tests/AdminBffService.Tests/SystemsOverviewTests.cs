using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using Platform.Shared.Web;
using TurnBasedGame.AdminBffService.Api.Systems;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The systems overview <c>GET /api/admin/systems</c> over HTTP — the real host, the components played by
/// <see cref="FakeComponents"/> answering <c>/version</c> and <c>/ready</c> in the platform's wire format: each
/// component's own state, read from the body of its <c>/ready</c>, and the Admin BFF's own read in-process.
/// Who may open it is covered in <see cref="BffAccessTests"/>.
/// </summary>
[TestFixture]
public sealed class SystemsOverviewTests
{
    private static FakeComponents Components => TestEnvironment.Components;

    [SetUp]
    public void SetUp() => Components.Reset();

    [Test]
    public async Task Overview_WithEveryComponentReady_ShouldNotBeDegraded()
    {
        TestLog.Arrange("a signed-in admin; every component ready");

        TestLog.Act("the admin opens the systems overview");
        var overview = await GetOverviewAsync();

        TestLog.Assert("the platform version and every component, in order, ready and with its version");
        overview.PlatformVersion.Should().Be(AdminBff.PlatformVersion);
        overview.Degraded.Should().BeFalse();
        overview.Components.Select(component => component.Name).Should().Equal(
            "identity-service", "chat-service", "game-service", "notification-service", "user-bff", "admin-bff");
        overview.Components.Should().OnlyContain(component => component.Health == ComponentHealth.Ready);
        Component(overview, "identity-service").Version!.Version.Should().Be(FakeComponents.Version);
        Component(overview, "identity-service").Checks.Should().Equal(new ReadinessCheck("postgres", HealthStatus.Healthy));
        Component(overview, "admin-bff").Version!.Service.Should().Be("admin-bff");
        Component(overview, "admin-bff").Version!.BuildTimeUtc.Should().NotBeNull("it states itself as its own /version does");
        Component(overview, "admin-bff").Version!.Commit.Should().MatchRegex(
            "^[0-9a-f]{40}$", "the build stamps the commit it was made from");
        var ownChecks = Component(overview, "admin-bff").Checks;
        ownChecks.Should().HaveCount(2).And.OnlyContain(check => check.Status == HealthStatus.Healthy);
        ownChecks.Should().ContainSingle(check => check.Name == RedisReadinessCheck.Name);
        ownChecks.Should().ContainSingle(check => check.Name.StartsWith("masstransit", StringComparison.Ordinal));
    }

    [Test]
    public async Task Overview_ShouldShowEachComponentsOwnState()
    {
        TestLog.Arrange("a signed-in admin; chat degraded (its broker down), notification unready, game down");
        Components.SetReadiness("chat", FakeReadiness.Degraded);
        Components.SetReadiness("notification", FakeReadiness.Unready);
        Components.SetReadiness("game", FakeReadiness.Down);

        TestLog.Act("the admin opens the systems overview");
        var overview = await GetOverviewAsync();

        TestLog.Assert("each component as its /ready said, with the checks it reported; the overview degraded");
        overview.Degraded.Should().BeTrue();

        var chat = Component(overview, "chat-service");
        chat.Health.Should().Be(ComponentHealth.Degraded);
        chat.Checks.Should().Equal(
            new ReadinessCheck("masstransit-bus", HealthStatus.Degraded), new ReadinessCheck("postgres", HealthStatus.Healthy));

        var notification = Component(overview, "notification-service");
        notification.Health.Should().Be(ComponentHealth.Unready);
        notification.Checks.Should().Equal(new ReadinessCheck("postgres", HealthStatus.Unhealthy));
        notification.Version.Should().NotBeNull("it still answers /version while unready");

        var game = Component(overview, "game-service");
        game.Health.Should().Be(ComponentHealth.Unreachable);
        game.Version.Should().BeNull();
        game.Checks.Should().BeEmpty();

        Component(overview, "identity-service").Health.Should().Be(ComponentHealth.Ready);
        Component(overview, "user-bff").Health.Should().Be(ComponentHealth.Ready);
        Component(overview, "admin-bff").Health.Should().Be(ComponentHealth.Ready);
    }

    private static async Task<SystemsOverviewDto> GetOverviewAsync()
    {
        var bff = TestEnvironment.Bff;
        using var client = AdminBff.Client(bff, await AdminBff.SeedSessionAsync(bff, AdminBff.AdminAccessToken));

        var response = await client.GetAsync("/api/admin/systems");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<SystemsOverviewDto>(PlatformJson.CreateDefault()))!;
    }

    private static ComponentStatusDto Component(SystemsOverviewDto overview, string name)
        => overview.Components.Should().ContainSingle(component => component.Name == name).Which;
}
