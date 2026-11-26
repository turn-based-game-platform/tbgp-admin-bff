using Microsoft.AspNetCore.Mvc.Testing;
using Platform.Shared.Testing;
using Testcontainers.Redis;

// The fixtures share one Redis, one identity stand-in and one host: they run one at a time, whatever a fixture may declare.
[assembly: LevelOfParallelism(1)]

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// What every test here runs against, started once: a real Redis (the session store), the stand-in for the
/// Identity Service as the authority, the stand-in for the platform's components, and the Admin BFF host with all
/// of them up. A fixture that needs a dependency down builds its own host (<see cref="AdminBff.Create"/>).
/// </summary>
[SetUpFixture]
public sealed class TestEnvironment
{
    public static RedisContainer Redis { get; private set; } = null!;
    public static FakeIdentityServer Identity { get; private set; } = null!;
    public static FakeComponents Components { get; private set; } = null!;
    public static WebApplicationFactory<Program> Bff { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        Redis = new RedisBuilder(TestImages.Redis).Build();
        await Redis.StartAsync();
        Identity = await FakeIdentityServer.StartAsync();
        Components = await FakeComponents.StartAsync();
        Bff = AdminBff.Create(Redis.GetConnectionString(), Identity.BaseAddress.AbsoluteUri);
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        await Bff.DisposeAsync();
        await Components.DisposeAsync();
        await Identity.DisposeAsync();
        await Redis.DisposeAsync();
    }
}
