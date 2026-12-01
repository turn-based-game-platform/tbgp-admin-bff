using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The BFF's environment — its addresses, connection strings and secrets — is its deployment's environment file, read when
/// it exists: a deployment without it has no environment, and the BFF does not start, its settings' check naming the first
/// key it misses — in Production as anywhere.
/// </summary>
[TestFixture]
public sealed class EnvironmentFileTests
{
    [Test]
    public void Production_WithoutItsEnvironment_ShouldNotStart_NamingAKeyItMisses()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Production));

        var start = () => factory.CreateClient();

        // Redis is the first of the environment's keys the BFF registers.
        start.Should().Throw<Exception>().Which.ToString().Should().Contain("ConnectionStrings:redis is required");
    }
}
