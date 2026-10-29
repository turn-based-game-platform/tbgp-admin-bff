using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using Platform.Shared.Web;
using Testcontainers.Redis;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// Readiness of the Admin BFF over HTTP — the real host against a real Redis: it checks its one dependency,
/// the Redis that holds the sessions, through the platform's shared connection. Readiness under real outages
/// is proven once, in the platform libraries.
/// </summary>
[TestFixture]
public sealed class ReadinessTests
{
    private RedisContainer _redis = null!;
    private WebApplicationFactory<Program> _bff = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _redis = new RedisBuilder("redis:7-alpine").Build();
        await _redis.StartAsync();

        _bff = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:redis", _redis.GetConnectionString());
            builder.ConfigureLogging(logging => logging.AddPlatformTestLogging());
        });
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_bff is not null)
        {
            await _bff.DisposeAsync();
        }

        if (_redis is not null)
        {
            await _redis.DisposeAsync();
        }
    }

    [Test]
    public async Task Ready_ShouldCheckTheSessionStore()
    {
        using var client = _bff.CreateClient();

        var response = await client.GetAsync("/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var report = await response.Content.ReadFromJsonAsync<ReadinessReport>(PlatformJson.CreateDefault());
        report!.Checks.Should().Equal(new ReadinessCheck(RedisReadinessCheck.Name, HealthStatus.Healthy));
    }
}
