using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Time.Testing;
using Platform.Shared.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The admin app's session lives eight hours at most from its sign-in, however it is used — a host of its own whose clock a
/// test moves instead of waiting, against the run's Redis. How the package caps a session, renews its idle time on the
/// person's requests only and ends a hub's connection with it is proven in the package; the lifetimes this BFF runs with
/// are read in <see cref="SettingsTests"/>.
/// </summary>
[TestFixture]
public sealed class SessionLifetimeTests
{
    private static readonly TimeSpan Cap = TimeSpan.FromHours(8);

    // The BFF's clock: the session's cap is counted by it; Redis keeps its own time.
    private readonly FakeTimeProvider _clock = new(TimeProvider.System.GetUtcNow());

    private WebApplicationFactory<Program> _bff = null!;

    [OneTimeSetUp]
    public void Start() => _bff = AdminBff.CreateOnClock(
        TestEnvironment.Redis.GetConnectionString(), TestEnvironment.Identity.BaseAddress.AbsoluteUri, _clock);

    [OneTimeTearDown]
    public async Task StopAsync() => await _bff.DisposeAsync();

    [SetUp]
    public void SetUp() => TestEnvironment.Components.Reset();

    [Test]
    public async Task ASession_ShouldEndEightHoursAfterItsSignIn_HoweverItIsUsed()
    {
        TestLog.Arrange("an admin's session a minute short of eight hours since its sign-in, its token good for a day");
        var secret = await AdminBff.SeedSessionAsync(_bff, AdminBff.AdminAccessToken, accessTokenExpiresIn: TimeSpan.FromDays(1));
        using var client = AdminBff.Client(_bff, secret);
        _clock.Advance(Cap - TimeSpan.FromMinutes(1));

        TestLog.Act("the admin works on, and again two minutes later");
        var used = await client.GetAsync("/api/admin/accounts");
        _clock.Advance(TimeSpan.FromMinutes(2));
        var pastTheCap = await client.GetAsync("/api/admin/accounts");

        TestLog.Assert("served up to its eighth hour; past it, no session");
        used.StatusCode.Should().Be(HttpStatusCode.OK, await used.Content.ReadAsStringAsync());
        await pastTheCap.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "General.Unauthorized");
    }
}
