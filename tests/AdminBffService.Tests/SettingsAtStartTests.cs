using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Platform.Shared.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// A BFF with a missing or invalid setting does not start, and the error names the key: its own sections and the ones
/// the platform reads for it. Each case starts from a whole, valid environment and breaks one key of it.
/// </summary>
[TestFixture]
public sealed class SettingsAtStartTests
{
    // What a deployment's environment file gives the BFF, and the platform's version the release gives it; the rest is
    // its committed appsettings.json.
    private static readonly (string Key, string Value)[] Environment =
    [
        ("ConnectionStrings:redis", "127.0.0.1:9,connectTimeout=500"),
        ("Bff:IdentityUrl", AdminBff.ClosedPort),
        ("Bff:ChatUrl", AdminBff.ClosedPort),
        ("Bff:GameUrl", AdminBff.ClosedPort),
        ("Bff:NotificationUrl", AdminBff.ClosedPort),
        ("Bff:UserBffUrl", AdminBff.ClosedPort),
        ("Bff:Authority", "http://identity.localhost"),
        ("Bff:ClientSecret", "a-test-secret"),
        ("Bff:RedirectUri", "https://localhost/signin-oidc"),
        ("Platform:Version", "9.9.9")
    ];

    [Test]
    public void TheWholeEnvironment_ShouldStartTheBff()
    {
        using var bff = Bff();

        var start = () => bff.Services;

        start.Should().NotThrow();
    }

    [TestCase("Bff:IdentityUrl", "not-an-address", "Bff:IdentityUrl")]
    [TestCase("Bff:ChatUrl", "", "Bff:ChatUrl")]
    [TestCase("Bff:GameUrl", "ftp://game", "Bff:GameUrl")]
    [TestCase("Bff:NotificationUrl", "", "Bff:NotificationUrl")]
    [TestCase("Bff:UserBffUrl", "", "Bff:UserBffUrl")]
    [TestCase("Bff:Authority", "", "Bff:Authority")]
    [TestCase("Bff:Authority", "http://identity.example", "Bff:Authority must be an https address")]
    [TestCase("Bff:RedirectUri", "", "Bff:RedirectUri")]
    [TestCase("Bff:RedirectUri", "http://bff.example/signin-oidc", "Bff:RedirectUri must be an https address")]
    [TestCase("Bff:ClientId", "", "Bff:ClientId")]
    [TestCase("Bff:ClientSecret", "", "Bff:ClientSecret")]
    [TestCase("Bff:SessionSlidingExpiration", "00:00:00", "Bff:SessionSlidingExpiration")]
    [TestCase("Bff:RefreshWindow", "-00:00:01", "Bff:RefreshWindow")]
    [TestCase("Platform:Version", "", "Platform:Version")]
    [TestCase("ConnectionStrings:redis", "", "ConnectionStrings:redis")]
    [TestCase("RateLimiting:ReadPermitLimit", "0", "RateLimiting:ReadPermitLimit")]
    [TestCase("ForwardedHeaders:KnownProxies:0", "not-an-address", "ForwardedHeaders:KnownProxies")]
    public void AnInvalidSetting_ShouldStopTheStart_NamingItsKey(string key, string value, string named)
    {
        using var bff = Bff((key, value));

        var start = () => bff.Services;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains(named));
    }

    private static WebApplicationFactory<Program> Bff(params (string Key, string Value)[] overrides)
        => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            foreach (var (key, value) in Environment.Concat(overrides))
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureLogging(logging => logging.AddPlatformTestLogging());
        });
}
