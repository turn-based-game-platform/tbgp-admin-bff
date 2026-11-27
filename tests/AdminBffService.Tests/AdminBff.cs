using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Platform.Shared.Bff;
using Platform.Shared.Testing;
using TurnBasedGame.AdminBffService.Api;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The Admin BFF host over HTTP for the tests: building it against chosen settings, a client the admin SPA would be,
/// seeding sessions as the sign-in flow would store them, and the platform problem body assertion.
/// </summary>
public static class AdminBff
{
    /// <summary>A port nothing listens on — a dependency that is down.</summary>
    public const string ClosedPort = "http://127.0.0.1:9";

    public const string PlatformVersion = "9.9.9";
    public const string SessionRefreshToken = "refresh-of-the-session";

    /// <summary>An access token as the Identity Service issues it to an admin (a JWT with the admin scope).</summary>
    public static readonly string AdminAccessToken = AccessToken("openid profile offline_access platform.admin");

    /// <summary>An access token of a signed-in player without the admin scope.</summary>
    public static readonly string PlayerAccessToken = AccessToken("openid profile offline_access");

    /// <summary>
    /// The BFF with its session store at <paramref name="redis"/>, its authority at <paramref name="authority"/>
    /// and every component behind <see cref="TestEnvironment.Components"/> — the environment its environment file would
    /// give it; <paramref name="settings"/> override the rest.
    /// </summary>
    public static WebApplicationFactory<Program> Create(string redis, string authority, params (string Key, string Value)[] settings)
    {
        var components = TestEnvironment.Components;
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:redis", redis);
            builder.UseSetting("Bff:Authority", authority);
            builder.UseSetting("Bff:ClientSecret", "a-test-secret");
            builder.UseSetting("Bff:IdentityUrl", components.UrlOf("identity"));
            builder.UseSetting("Bff:ChatUrl", components.UrlOf("chat"));
            builder.UseSetting("Bff:GameUrl", components.UrlOf("game"));
            builder.UseSetting("Bff:NotificationUrl", components.UrlOf("notification"));
            builder.UseSetting("Bff:UserBffUrl", components.UrlOf("user-bff"));
            builder.UseSetting("Bff:RedirectUri", "https://localhost/signin-oidc");
            builder.UseSetting("Platform:Version", PlatformVersion);
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureLogging(logging => logging.AddPlatformTestLogging());
            builder.ConfigureServices(services => services.AddLogging(logging => logging.AddFakeLogging()));
        });
    }

    /// <summary>
    /// A client of the BFF over HTTPS (the identity provider's client refuses the sign-in over plain HTTP on an https
    /// address), with the session cookie and the CSRF header the admin SPA would send.
    /// </summary>
    public static HttpClient Client(WebApplicationFactory<Program> bff, string? secret = null, bool csrf = true)
    {
        var client = bff.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        if (secret is not null)
        {
            client.DefaultRequestHeaders.Add("Cookie", $"{AdminBffApplication.Definition.SessionCookieName}={secret}");
        }

        if (csrf)
        {
            client.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);
        }

        return client;
    }

    /// <summary>Stores a session as the sign-in flow would and returns the secret its cookie would hold.</summary>
    public static async Task<string> SeedSessionAsync(
        WebApplicationFactory<Program> bff, string accessToken, TimeSpan? accessTokenExpiresIn = null)
    {
        var secret = SessionSecret.Create();
        var session = new BffSession
        {
            SessionId = Guid.CreateVersion7().ToString("N"),
            StoreKey = SessionSecret.StoreKeyOf(secret),
            AccessToken = accessToken,
            RefreshToken = SessionRefreshToken,
            AccessTokenExpiresAtUtc = DateTimeOffset.UtcNow.Add(accessTokenExpiresIn ?? TimeSpan.FromHours(1)),
            UserId = Guid.CreateVersion7().ToString()
        };

        using var scope = bff.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISessionStore>().SaveAsync(session);
        return secret;
    }

    public static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, body);
        var problem = JsonDocument.Parse(body).RootElement;
        problem.GetProperty("errorCode").GetString().Should().Be(errorCode, body);
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty(body);
    }

    // The BFF reads the scopes from the token and never validates it, so the test token is unsigned.
    private static string AccessToken(string scope) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Claims = new Dictionary<string, object>
        {
            ["sub"] = Guid.CreateVersion7().ToString(),
            ["scope"] = scope
        }
    });
}
