using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Platform.Shared.Testing;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// A BFF with a missing or invalid setting does not start, and the error names the key: the addresses it proxies to and
/// the sections it registers itself. Each case starts from a whole, valid environment and breaks one key of it; the
/// sign-in's, the session's and the release's keys are the BFF package's, which its own tests hold.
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
        ("Bff:PostLogoutRedirectUri", "https://localhost/signout-callback-oidc"),
        ("RabbitMQ:Host", TestBroker.UnreachableHost),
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
    [TestCase("Bff:PostLogoutRedirectUri", "", "Bff:PostLogoutRedirectUri must be an absolute http(s) address")]
    [TestCase("RabbitMQ:Host", "", "RabbitMQ:Host is required")]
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
