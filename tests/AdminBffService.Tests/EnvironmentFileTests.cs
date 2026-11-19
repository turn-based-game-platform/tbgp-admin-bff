using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>The BFF reads its deployment's environment file, and in Production it does not start without it.</summary>
[TestFixture]
public sealed class EnvironmentFileTests
{
    [Test]
    public void Production_WithoutTheEnvironmentFile_ShouldNotStart()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Production));

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Which.ToString().Should().Contain(EnvironmentFileExtensions.DefaultPath);
    }
}
