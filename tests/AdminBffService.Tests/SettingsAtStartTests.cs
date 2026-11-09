using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Platform.Shared.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// A BFF with a missing or invalid setting does not start, and the error names the key: its own sections and the ones
/// the platform reads for it.
/// </summary>
[TestFixture]
public sealed class SettingsAtStartTests
{
    [TestCase("Bff:IdentityUrl", "not-an-address", "Bff:IdentityUrl")]
    [TestCase("Bff:ChatUrl", "", "Bff:ChatUrl")]
    [TestCase("Bff:GameUrl", "ftp://game", "Bff:GameUrl")]
    [TestCase("Bff:NotificationUrl", "", "Bff:NotificationUrl")]
    [TestCase("Bff:UserBffUrl", "", "Bff:UserBffUrl")]
    [TestCase("Bff:Authority", "", "Bff:Authority")]
    [TestCase("Bff:RedirectUri", "", "Bff:RedirectUri")]
    [TestCase("Bff:ClientId", "", "Bff:ClientId")]
    [TestCase("Bff:ClientSecret", "", "Bff:ClientSecret")]
    [TestCase("Bff:SessionSlidingExpiration", "00:00:00", "Bff:SessionSlidingExpiration")]
    [TestCase("Bff:RefreshWindow", "-00:00:01", "Bff:RefreshWindow")]
    [TestCase("Platform:Version", "", "Platform:Version")]
    [TestCase("RateLimiting:ReadPermitLimit", "0", "RateLimiting:ReadPermitLimit")]
    [TestCase("ForwardedHeaders:KnownProxies:0", "not-an-address", "ForwardedHeaders:KnownProxies")]
    public void AnInvalidSetting_ShouldStopTheStart_NamingItsKey(string key, string value, string named)
    {
        using var bff = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:redis", "127.0.0.1:9,connectTimeout=500");
            builder.UseSetting(key, value);
            builder.ConfigureLogging(logging => logging.AddPlatformTestLogging());
        });

        var start = () => bff.Services;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains(named));
    }
}
