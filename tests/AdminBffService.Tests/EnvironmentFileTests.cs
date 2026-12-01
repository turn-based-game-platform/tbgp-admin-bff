using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The BFF reads its deployment's environment file when it exists, in any environment; a deployment without it — and
/// without the keys in its place — does not start, and names the key it misses rather than the file.
/// </summary>
[TestFixture]
public sealed class EnvironmentFileTests
{
    [Test]
    public void Production_WithoutItsEnvironment_ShouldNotStart_NamingTheKeyItMisses()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Production));

        var start = () => factory.CreateClient();

        // Redis is the first key of the deployment's environment the registrations read.
        start.Should().Throw<Exception>().Which.ToString().Should().Contain("ConnectionStrings:redis is required");
    }
}
