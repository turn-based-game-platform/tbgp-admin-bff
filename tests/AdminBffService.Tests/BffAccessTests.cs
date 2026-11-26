using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Client;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using Platform.Shared.Web;
using StackExchange.Redis;
using TurnBasedGame.AdminBffService.Api.Auth;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// Access to the Admin BFF over HTTP — the real host against a real Redis, its OpenIddict client against a
/// protocol-level stand-in for the Identity Service (<see cref="FakeIdentityServer"/>), the proxied services
/// played by <see cref="FakeComponents"/>. An admin session is required by default (no session → 401, a player
/// → 403), the CSRF header on every API call; the session's token reaches the service, is refreshed near
/// expiry, and a rejected refresh ends the session.
/// </summary>
[TestFixture]
public sealed class BffAccessTests
{
    // The edge proxy every request comes from when the BFF sits behind it, as behind nginx.
    private static readonly IPAddress EdgeProxyAddress = IPAddress.Parse("10.0.0.5");

    private WebApplicationFactory<Program> _bffWithIdentityDown = null!;
    private WebApplicationFactory<Program> _bffWithRedisDown = null!;

    private static WebApplicationFactory<Program> Bff => TestEnvironment.Bff;
    private static FakeIdentityServer Identity => TestEnvironment.Identity;
    private static FakeComponents Components => TestEnvironment.Components;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _bffWithIdentityDown = AdminBff.Create(TestEnvironment.Redis.GetConnectionString(), AdminBff.ClosedPort);
        _bffWithRedisDown = AdminBff.Create("127.0.0.1:9,connectTimeout=500", Identity.BaseAddress.AbsoluteUri);
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await _bffWithRedisDown.DisposeAsync();
        await _bffWithIdentityDown.DisposeAsync();
    }

    [SetUp]
    public void SetUp()
    {
        Identity.Reset();
        Components.Reset();
    }

    // ── an admin session is required by default ──────────────────────────────────────────────────

    [TestCase("/api/admin/players")]
    [TestCase("/api/admin/systems")]
    [TestCase("/api/no-such-route")]
    [TestCase("/hubs/notifications/negotiate")]
    public async Task Anonymous_ShouldBe401_WithAProblemBody(string path)
    {
        using var client = AdminBff.Client(Bff);

        var response = await client.GetAsync(path);

        await AdminBff.ShouldBeProblem(response, HttpStatusCode.Unauthorized, "General.Unauthorized");
        Components.Forwarded.Should().BeEmpty();
    }

    [TestCase("/api/admin/players")]
    [TestCase("/api/admin/systems")]
    [TestCase("/hubs/notifications/negotiate")]
    public async Task Player_ShouldBe403_AndNotReachTheService(string path)
    {
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.PlayerAccessToken));

        var response = await client.GetAsync(path);

        await AdminBff.ShouldBeProblem(response, HttpStatusCode.Forbidden, "General.Forbidden");
        Components.Forwarded.Should().BeEmpty();
    }

    [TestCase("/health")]
    [TestCase("/ready")]
    [TestCase("/version")]
    public async Task ProcessEndpoints_ShouldStayAnonymous(string path)
    {
        using var client = AdminBff.Client(Bff);

        var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Test]
    public void TheRoutesAnyoneMayCall_ShouldBeTheSignInFlowAndTheProbes()
    {
        var open = RouteAccess.Of(Bff.Services).Where(route => route.Anonymous).Select(route => route.Route);

        open.Should().BeEquivalentTo("GET /login", "GET /signin-oidc", "POST /logout", "GET /health", "GET /ready", "GET /version");
    }

    [Test]
    public async Task Ready_ShouldCheckTheSessionStore()
    {
        using var client = AdminBff.Client(Bff);

        var response = await client.GetAsync("/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var report = await response.Content.ReadFromJsonAsync<ReadinessReport>(PlatformJson.CreateDefault());
        report!.Checks.Should().Equal(new ReadinessCheck(RedisReadinessCheck.Name, HealthStatus.Healthy));
    }

    [Test]
    public async Task Login_ShouldStayAnonymous_AndRedirectToTheIdentityService()
    {
        using var client = AdminBff.Client(Bff);

        var response = await client.GetAsync("/login");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
        response.Headers.Location!.AbsoluteUri.Should().StartWith(new Uri(Identity.BaseAddress, "connect/authorize").AbsoluteUri);
    }

    [Test]
    public async Task SignIn_ShouldKeepTheAccessTokensOwnExpiry()
    {
        TestLog.Arrange("the Identity Service issues access tokens for five minutes, as the platform does");
        Identity.AccessTokenLifetime = TimeSpan.FromMinutes(5);
        Identity.AccessTokenAtSignIn = AdminBff.AdminAccessToken;

        TestLog.Act("the admin goes through the whole sign-in flow");
        var (browser, secret) = await AdminBff.SignInAsync(Bff);
        browser.Dispose();

        TestLog.Assert("a session with the tokens of the exchange, expiring when the access token does");
        var session = await AdminBff.GetSessionAsync(Bff, secret);
        session!.AccessToken.Should().Be(AdminBff.AdminAccessToken);
        session.RefreshToken.Should().Be(FakeIdentityServer.SignedInRefreshToken);
        session.UserId.Should().Be(Identity.Subject);
        session.AccessTokenExpiresAtUtc.Should().BeCloseTo(DateTimeOffset.UtcNow.AddMinutes(5), TimeSpan.FromSeconds(30));
    }

    [Test]
    public async Task ASignedInAdmin_ShouldPassThePolicy_ByTheScopesOfTheIssuedToken()
    {
        TestLog.Arrange("the Identity Service signs an admin in");
        Identity.AccessTokenAtSignIn = AdminBff.AdminAccessToken;

        TestLog.Act("the admin signs in and calls a proxied API route with nothing but the browser's cookie");
        var (browser, _) = await AdminBff.SignInAsync(Bff);
        using (browser)
        {
            browser.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);
            var response = await browser.GetAsync("/api/admin/players");

            TestLog.Assert("the policy let the admin through; the service received the token of the exchange");
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            Components.Forwarded.Should().Equal(
                new ForwardedRequest("identity", "GET", "/admin/players", $"Bearer {AdminBff.AdminAccessToken}"));
        }
    }

    [Test]
    public async Task TheCookie_ShouldHoldASecret_ThatOpensTheSession_AndTheServerDoesNotKeep()
    {
        TestLog.Arrange("an admin who has signed in");
        Identity.AccessTokenAtSignIn = AdminBff.AdminAccessToken;
        var (browser, secret) = await AdminBff.SignInAsync(Bff);
        using (browser)
        {
            browser.DefaultRequestHeaders.Add(CsrfHeaderMiddleware.HeaderName, CsrfHeaderMiddleware.HeaderValue);

            TestLog.Act("the browser calls the API with nothing but its cookie");
            var response = await browser.GetAsync("/api/admin/systems");

            TestLog.Assert("the session opens; its id is a UUIDv7 of its own, its key the hash, the secret stored nowhere");
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var session = await AdminBff.GetSessionAsync(Bff, secret);
            Guid.Parse(session!.SessionId).Version.Should().Be(7);
            session.StoreKey.Should().Be(SessionSecret.StoreKeyOf(secret));
            JsonSerializer.Serialize(session).Should().NotContain(secret);
        }
    }

    [Test]
    public async Task AnUnknownCookie_ShouldBe401()
    {
        using var client = AdminBff.Client(Bff, SessionSecret.Create());

        var response = await client.GetAsync("/api/admin/systems");

        await AdminBff.ShouldBeProblem(response, HttpStatusCode.Unauthorized, "General.Unauthorized");
    }

    // ── https by the BFF's public address ────────────────────────────────────────────────────────

    [Test]
    public async Task OnAnHttpsAddress_TheSessionCookie_ShouldBeSecure()
    {
        var (browser, sessionCookie) = await AdminBff.SignInThroughAsync(Bff, "https://localhost");
        browser.Dispose();

        AdminBff.IsSecure(sessionCookie).Should().BeTrue(sessionCookie);
    }

    // OpenIddict throws here: an https deployment reached over plain http is a misconfiguration (an edge proxy the BFF
    // does not trust), so it is the deployment's error — a 500 the operator sees in the logs, not the browser's 4xx.
    [Test]
    public async Task OnAnHttpsAddress_ASignInOverPlainHttp_ShouldNotStart()
    {
        using var client = Bff.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://localhost")
        });

        var response = await client.GetAsync("/login");

        await AdminBff.ShouldBeProblem(response, HttpStatusCode.InternalServerError, "General.Internal");
        response.Headers.Location.Should().BeNull("the browser is not sent on to the identity provider");
    }

    [Test]
    public async Task OnALocalHttpAddress_TheSignIn_ShouldRunOverHttp_WithACookieThatIsNotSecure()
    {
        TestLog.Arrange("a BFF whose public address is local and plain http, as on the local stack");
        await using var bff = AdminBff.Create(
            TestEnvironment.Redis.GetConnectionString(), Identity.BaseAddress.AbsoluteUri,
            ("Bff:RedirectUri", "http://localhost/signin-oidc"));

        TestLog.Act("an admin goes through the whole sign-in flow over http");
        var (browser, sessionCookie) = await AdminBff.SignInThroughAsync(bff, "http://localhost");
        browser.Dispose();

        TestLog.Assert("signed in; the session cookie is not Secure — a browser would not send it back over http");
        AdminBff.IsSecure(sessionCookie).Should().BeFalse(sessionCookie);
    }

    // A browser drops a SameSite=None cookie that is not Secure, so over plain http the sign-in could never come back
    // (ID2129); a test client keeps it anyway, which is how the flow above passed while a browser failed.
    [TestCase("https://localhost/signin-oidc", "https://localhost")]
    [TestCase("http://localhost/signin-oidc", "http://localhost")]
    public async Task TheSignInsCorrelationCookie_ShouldBeLax_SoABrowserKeepsIt(string redirectUri, string baseAddress)
    {
        await using var bff = AdminBff.Create(
            TestEnvironment.Redis.GetConnectionString(), Identity.BaseAddress.AbsoluteUri, ("Bff:RedirectUri", redirectUri));
        using var client = bff.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri(baseAddress)
        });

        var login = await client.GetAsync("/login");

        login.StatusCode.Should().Be(HttpStatusCode.Redirect, await login.Content.ReadAsStringAsync());
        login.Headers.GetValues("Set-Cookie").Single(cookie => cookie.StartsWith("OpenIddict.Client.State", StringComparison.Ordinal))
            .Should().ContainEquivalentOf("samesite=lax");
    }

    [Test]
    public async Task BehindATrustedProxy_ASignInForwardedAsHttps_ShouldStart()
    {
        TestLog.Arrange("a BFF on an https address behind the edge proxy it trusts, which takes TLS off");
        await using var bff = AdminBff.Create(
                TestEnvironment.Redis.GetConnectionString(), Identity.BaseAddress.AbsoluteUri,
                ("ForwardedHeaders:KnownProxies:0", EdgeProxyAddress.ToString()))
            .WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddPlatformTestRemoteAddress(EdgeProxyAddress)));
        using var client = bff.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://localhost")
        });
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        TestLog.Act("the proxy forwards a browser's sign-in over http, naming https as the browser's scheme");
        var response = await client.GetAsync("/login");

        TestLog.Assert("the sign-in starts: the browser is sent on to the identity provider");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
        response.Headers.Location!.AbsoluteUri.Should().StartWith(new Uri(Identity.BaseAddress, "connect/authorize").AbsoluteUri);
    }

    // ── the key ring of the sign-in ──────────────────────────────────────────────────────────────

    [Test]
    public async Task TheKeyRing_ShouldLiveInRedis_UnderThisBffsKey()
    {
        TestLog.Arrange("a BFF that has protected the state of a sign-in");
        using (var client = AdminBff.Client(Bff))
        {
            (await client.GetAsync("/login")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        }

        TestLog.Assert("its keys are in Redis, under the BFF's own key, one XML element each");
        var keys = await Bff.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase().ListRangeAsync(KeyRing.RedisKey);
        keys.Should().NotBeEmpty();
        keys.Should().OnlyContain(key => key.ToString().StartsWith("<key ", StringComparison.Ordinal));
    }

    [Test]
    public void TheOpenIddictClient_ShouldHoldItsKeysInMemory_WithNoCertificate()
    {
        var client = Bff.Services.GetRequiredService<IOptionsMonitor<OpenIddictClientOptions>>().CurrentValue;

        client.EncryptionCredentials.Should().NotBeEmpty().And.OnlyContain(credentials => credentials.Key is RsaSecurityKey);
        client.SigningCredentials.Should().NotBeEmpty().And.OnlyContain(credentials => credentials.Key is RsaSecurityKey);
    }

    [Test]
    public async Task ASignInStartedOnOneInstance_ShouldCompleteOnAnother()
    {
        TestLog.Arrange("a second instance of the BFF on the same Redis, its OpenIddict client with keys of its own");
        await using var second = AdminBff.Create(TestEnvironment.Redis.GetConnectionString(), Identity.BaseAddress.AbsoluteUri);
        using var onFirst = Bff.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        using var onSecond = second.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        using var identityPage = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

        TestLog.Act("the browser starts the sign-in on the first instance and comes back to the second, with its cookies");
        var login = await onFirst.GetAsync("/login");
        var authorized = await identityPage.GetAsync(login.Headers.Location);
        using var callback = new HttpRequestMessage(HttpMethod.Get, authorized.Headers.Location);
        callback.Headers.Add("Cookie", string.Join("; ", login.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';')[0])));
        var response = await onSecond.SendAsync(callback);

        TestLog.Assert("the second instance completes it: the state reads, a session opens, its cookie is set");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
        response.Headers.GetValues("Set-Cookie").Should().Contain(cookie => cookie.StartsWith($"{AuthEndpoints.SessionCookieName}=", StringComparison.Ordinal));
    }

    // ── CSRF header ──────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task ApiCall_WithoutTheCsrfHeader_ShouldBe403_AndNotReachTheService()
    {
        TestLog.Arrange("a signed-in admin whose request lacks the X-CSRF header");
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken), csrf: false);

        TestLog.Act("the admin calls a proxied API route");
        var response = await client.GetAsync("/api/admin/players");

        TestLog.Assert("refused in the BFF with the CSRF error code; nothing reached the service");
        await AdminBff.ShouldBeProblem(response, HttpStatusCode.Forbidden, CsrfHeaderMiddleware.ErrorCode);
        Components.Forwarded.Should().BeEmpty();
    }

    // ── removed endpoints ────────────────────────────────────────────────────────────────────────

    [TestCase("/api/admin/dashboard")]
    [TestCase("/api/admin/version")]
    public async Task RemovedEndpoint_ShouldBe404(string path)
    {
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken));

        var response = await client.GetAsync(path);

        await AdminBff.ShouldBeProblem(response, HttpStatusCode.NotFound, "General.NotFound");
    }

    // ── the proxy carries the session's token ────────────────────────────────────────────────────

    [Test]
    public async Task ProxiedCall_ShouldCarryTheSessionsAccessToken()
    {
        TestLog.Arrange("a signed-in admin with a fresh access token");
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken));

        TestLog.Act("the admin calls a proxied API route");
        var response = await client.GetAsync("/api/admin/players");

        TestLog.Assert("the Identity Service received the session's token on its admin route; no refresh happened");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Components.Forwarded.Should().Equal(
            new ForwardedRequest("identity", "GET", "/admin/players", $"Bearer {AdminBff.AdminAccessToken}"));
        Identity.RefreshRequests.Should().BeEmpty();
    }

    // Every admin endpoint of the services, as the admin SPA calls it: a route left out here answers 404.
    [TestCase("GET", "/api/admin/players", "identity", "/admin/players")]
    [TestCase("POST", "/api/admin/players/42/ban", "identity", "/admin/players/42/ban")]
    [TestCase("POST", "/api/admin/players/42/unban", "identity", "/admin/players/42/unban")]
    [TestCase("POST", "/api/admin/players/42/reactivate", "identity", "/admin/players/42/reactivate")]
    [TestCase("POST", "/api/admin/players/42/deactivate", "identity", "/players/42/deactivate")]
    [TestCase("POST", "/api/admin/players/42/grant-admin", "identity", "/admin/players/42/grant-admin")]
    [TestCase("POST", "/api/admin/players/42/revoke-admin", "identity", "/admin/players/42/revoke-admin")]
    [TestCase("GET", "/api/admin/email-templates", "identity", "/admin/email-templates")]
    [TestCase("PATCH", "/api/admin/email-templates/7", "identity", "/admin/email-templates/7")]
    [TestCase("POST", "/api/admin/email-templates/7/publish", "identity", "/admin/email-templates/7/publish")]
    [TestCase("GET", "/api/admin/conversations/9/messages", "chat", "/admin/conversations/9/messages")]
    [TestCase("POST", "/api/admin/conversations/9/broadcast", "chat", "/admin/conversations/9/broadcast")]
    [TestCase("GET", "/api/admin/sessions", "game", "/admin/sessions")]
    [TestCase("GET", "/api/admin/sessions/5/history", "game", "/admin/sessions/5/history")]
    [TestCase("POST", "/api/admin/sessions/5/force-finish", "game", "/admin/sessions/5/force-finish")]
    [TestCase("POST", "/api/admin/sessions/5/rollback", "game", "/admin/sessions/5/rollback")]
    public async Task AdminRoute_ShouldReachItsService(string method, string path, string component, string servicePath)
    {
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken));

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Components.Forwarded.Should().Equal(
            new ForwardedRequest(component, method, servicePath, $"Bearer {AdminBff.AdminAccessToken}"));
    }

    [Test]
    public async Task HubNegotiation_ShouldReachTheNotificationService_WithTheSessionsToken()
    {
        TestLog.Arrange("a signed-in admin");
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken));

        TestLog.Act("the SignalR client negotiates the notification hub, as it does before connecting");
        var response = await client.PostAsync("/hubs/notifications/negotiate?negotiateVersion=1", content: null);

        TestLog.Assert("the negotiation reached the Notification Service with the session's token");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Components.Forwarded.Should().Equal(new ForwardedRequest(
            "notification", "POST", "/hubs/notifications/negotiate?negotiateVersion=1", $"Bearer {AdminBff.AdminAccessToken}"));
    }

    [Test]
    public async Task ProxiedCall_NearExpiry_ShouldRefreshTheTokenFirst()
    {
        TestLog.Arrange("a signed-in admin whose access token expires within the refresh window");
        var secret = await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken, accessTokenExpiresIn: TimeSpan.FromSeconds(10));
        using var client = AdminBff.Client(Bff, secret);

        TestLog.Act("the admin calls a proxied API route");
        var response = await client.GetAsync("/api/admin/players");

        TestLog.Assert("refreshed with the session's refresh token; the service got the new token; the rotated tokens are stored");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Identity.RefreshRequests.Should().Equal(AdminBff.SessionRefreshToken);
        Components.Forwarded.Select(request => request.Authorization)
            .Should().Equal($"Bearer {FakeIdentityServer.RefreshedAccessToken}");
        var stored = await AdminBff.GetSessionAsync(Bff, secret);
        stored!.AccessToken.Should().Be(FakeIdentityServer.RefreshedAccessToken);
        stored.RefreshToken.Should().Be(FakeIdentityServer.RotatedRefreshToken);
    }

    [Test]
    public async Task TheTokensExpiry_ShouldBeJudgedByTheBffsClock()
    {
        TestLog.Arrange("a BFF whose clock reads two hours ago, and a session whose access token expires in ten seconds of real time");
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow().AddHours(-2));
        await using var bff = AdminBff.Create(TestEnvironment.Redis.GetConnectionString(), Identity.BaseAddress.AbsoluteUri)
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock)));
        var secret = await AdminBff.SeedSessionAsync(bff, AdminBff.AdminAccessToken, accessTokenExpiresIn: TimeSpan.FromSeconds(10));
        using var client = AdminBff.Client(bff, secret);

        TestLog.Act("the admin calls a proxied API route");
        var response = await client.GetAsync("/api/admin/players");

        TestLog.Assert("by the BFF's clock the token has two hours left: no refresh, the service gets the session's own token");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Identity.RefreshRequests.Should().BeEmpty();
        Components.Forwarded.Select(request => request.Authorization).Should().Equal($"Bearer {AdminBff.AdminAccessToken}");
    }

    [Test]
    public async Task AfterARefresh_TheScopesOfTheNewToken_ShouldDecide()
    {
        TestLog.Arrange("an admin near expiry; the Identity Service refreshes to a token without the admin scope");
        Identity.AccessTokenAtRefresh = AdminBff.PlayerAccessToken;
        var secret = await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken, accessTokenExpiresIn: TimeSpan.FromSeconds(10));
        using var client = AdminBff.Client(Bff, secret);

        TestLog.Act("two calls: the first refreshes the token, the second is read with the new one");
        var first = await client.GetAsync("/api/admin/players");
        var second = await client.GetAsync("/api/admin/players");

        TestLog.Assert("the first passes on the old token's scopes, the second is refused on the new one's");
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        await AdminBff.ShouldBeProblem(second, HttpStatusCode.Forbidden, "General.Forbidden");
    }

    [Test]
    public async Task ProxiedCall_WhenTheRefreshTokenIsRejected_ShouldBe401_AndEndTheSession()
    {
        TestLog.Arrange("a signed-in admin near expiry whose refresh token the Identity Service rejects");
        Identity.RejectRefreshTokens = true;
        var secret = await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken, accessTokenExpiresIn: TimeSpan.FromSeconds(10));
        using var client = AdminBff.Client(Bff, secret);

        TestLog.Act("the admin calls a proxied API route");
        var response = await client.GetAsync("/api/admin/players");

        TestLog.Assert("401 in the BFF, the session deleted and the cookie cleared; nothing proxied");
        await AdminBff.ShouldBeProblem(response, HttpStatusCode.Unauthorized, "General.Unauthorized");
        (await AdminBff.GetSessionAsync(Bff, secret)).Should().BeNull();
        response.Headers.GetValues("Set-Cookie").Should().Contain(c => c.StartsWith($"{AuthEndpoints.SessionCookieName}=;", StringComparison.Ordinal));
        Components.Forwarded.Should().BeEmpty();
    }

    [Test]
    public async Task ProxiedCall_WhenTheIdentityServiceIsDown_ShouldBe502_AndKeepTheSession()
    {
        TestLog.Arrange("a signed-in admin near expiry; the Identity Service is unreachable");
        var secret = await AdminBff.SeedSessionAsync(
            _bffWithIdentityDown, AdminBff.AdminAccessToken, accessTokenExpiresIn: TimeSpan.FromSeconds(10));
        using var client = AdminBff.Client(_bffWithIdentityDown, secret);

        TestLog.Act("the admin calls a proxied API route");
        var response = await client.GetAsync("/api/admin/players");

        TestLog.Assert("an upstream failure, not a sign-out: 502 and the session kept");
        await AdminBff.ShouldBeProblem(response, HttpStatusCode.BadGateway, "General.UpstreamFailure");
        (await AdminBff.GetSessionAsync(_bffWithIdentityDown, secret)).Should().NotBeNull();
    }

    // ── the limit of reads ───────────────────────────────────────────────────────────────────────

    [Test]
    public async Task ReadsOverTheLimit_ShouldBe429_WithRetryAfter()
    {
        TestLog.Arrange("a BFF that allows two reads a minute, and a signed-in admin");
        await using var bff = AdminBff.Create(
            TestEnvironment.Redis.GetConnectionString(), Identity.BaseAddress.AbsoluteUri,
            ("RateLimiting:ReadPermitLimit", "2"));
        using var client = AdminBff.Client(bff, await AdminBff.SeedSessionAsync(bff, AdminBff.AdminAccessToken));

        TestLog.Act("the admin reads three times");
        var first = await client.GetAsync("/api/admin/players");
        var second = await client.GetAsync("/api/admin/players");
        var third = await client.GetAsync("/api/admin/players");

        TestLog.Assert("two pass, the third is refused and told when to come back");
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        await AdminBff.ShouldBeProblem(third, HttpStatusCode.TooManyRequests, "General.TooManyRequests");
        third.Headers.RetryAfter.Should().NotBeNull();
    }

    // ── logout ───────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Logout_ShouldEndTheSession_AndRevokeTheRefreshToken()
    {
        TestLog.Arrange("a signed-in admin");
        var secret = await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken);
        using var client = AdminBff.Client(Bff, secret);

        TestLog.Act("the admin signs out");
        var response = await client.PostAsync("/logout", content: null);

        TestLog.Assert("the session deleted, the cookie cleared and the refresh token revoked");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await AdminBff.GetSessionAsync(Bff, secret)).Should().BeNull();
        response.Headers.GetValues("Set-Cookie").Should().Contain(c => c.StartsWith($"{AuthEndpoints.SessionCookieName}=;", StringComparison.Ordinal));
        Identity.RevokedTokens.Should().Equal(AdminBff.SessionRefreshToken);
    }

    [Test]
    public async Task Logout_WhenTheIdentityServiceIsDown_ShouldStillEndTheSession()
    {
        TestLog.Arrange("a signed-in admin; the Identity Service is unreachable");
        var secret = await AdminBff.SeedSessionAsync(_bffWithIdentityDown, AdminBff.AdminAccessToken);
        using var client = AdminBff.Client(_bffWithIdentityDown, secret);

        TestLog.Act("the admin signs out");
        var response = await client.PostAsync("/logout", content: null);

        TestLog.Assert("signed out here anyway: the session deleted, the cookie cleared");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await AdminBff.GetSessionAsync(_bffWithIdentityDown, secret)).Should().BeNull();
        response.Headers.GetValues("Set-Cookie").Should().Contain(c => c.StartsWith($"{AuthEndpoints.SessionCookieName}=;", StringComparison.Ordinal));
    }

    // ── the milestones in the log ────────────────────────────────────────────────────────────────

    [Test]
    public async Task SigningInAndOut_ShouldWriteALineEach_NamingTheSession_NeverItsSecret()
    {
        TestLog.Arrange("an admin of a known account who has signed in");
        Identity.Subject = Guid.CreateVersion7().ToString();
        Identity.AccessTokenAtSignIn = AdminBff.AdminAccessToken;
        var (browser, secret) = await AdminBff.SignInAsync(Bff);
        var session = await AdminBff.GetSessionAsync(Bff, secret);

        TestLog.Act("the admin signs out");
        using (browser)
        {
            (await browser.PostAsync("/logout", content: null)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        TestLog.Assert("one line each, the account on the sign-in; the cookie's secret in no line");
        var signedIn = Lines(nameof(BffLog.SignedIn), session!.SessionId).Should().ContainSingle().Subject;
        signedIn.Level.Should().Be(LogLevel.Information);
        signedIn.StructuredState.Should().Contain(new KeyValuePair<string, string?>("UserId", Identity.Subject));
        Lines(nameof(BffLog.SignedOut), session.SessionId).Should().ContainSingle();
        Bff.Services.GetFakeLogCollector().GetSnapshot().Should().NotContain(record => record.Message.Contains(secret));
    }

    [Test]
    public async Task ARejectedRefreshToken_ShouldWriteThatTheSessionEnded()
    {
        TestLog.Arrange("a session near expiry whose refresh token the Identity Service rejects");
        Identity.RejectRefreshTokens = true;
        var secret = await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken, accessTokenExpiresIn: TimeSpan.FromSeconds(10));
        var session = await AdminBff.GetSessionAsync(Bff, secret);
        using var client = AdminBff.Client(Bff, secret);

        TestLog.Act("the admin calls a proxied route");
        await client.GetAsync("/api/admin/players");

        TestLog.Assert("one line naming the session");
        Lines(nameof(BffLog.SessionClosed), session!.SessionId).Should().ContainSingle()
            .Which.Level.Should().Be(LogLevel.Information);
    }

    private static List<FakeLogRecord> Lines(string name, string sessionId) =>
        [.. Bff.Services.GetFakeLogCollector().GetSnapshot().Where(record => record.Id.Name == name
            && record.StructuredState != null
            && record.StructuredState.Contains(new KeyValuePair<string, string?>("SessionId", sessionId)))];

    // ── a query stays out of the log ─────────────────────────────────────────────────────────────

    // A query is the admin's: a registry's search text, its filters, the hub's connection. The log names a request by
    // its path; the proxy's own lines ("Proxying to" the address with its query) start at Warning.
    [Test]
    public async Task AProxiedRequest_ShouldWriteNoLineCarryingItsQuery()
    {
        TestLog.Arrange("a signed-in admin");
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken));
        var text = $"searched-{Guid.CreateVersion7():N}";

        TestLog.Act("the admin searches the registry of players by a text");
        var response = await client.GetAsync($"/api/admin/players?q={text}");

        TestLog.Assert("the search reached the Identity Service with its text; no line of the log carries it");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Components.Forwarded.Should().Equal(new ForwardedRequest(
            "identity", "GET", $"/admin/players?q={text}", $"Bearer {AdminBff.AdminAccessToken}"));
        var carrying = Bff.Services.GetFakeLogCollector().GetSnapshot()
            .Where(record => Carries(record, text))
            .Select(record => $"{record.Category}: {record.Message}");
        string.Join(Environment.NewLine, carrying).Should().BeEmpty("a query reaches the service, never the log");
    }

    // What a line ships to Seq: its message, its properties, its exception and the scopes around it.
    private static bool Carries(FakeLogRecord record, string text) =>
        new[] { record.Message, record.Exception?.ToString() }
            .Concat(record.StructuredState?.Select(property => property.Value) ?? [])
            .Concat(record.Scopes.SelectMany(Rendered))
            .Any(value => value?.Contains(text, StringComparison.Ordinal) == true);

    private static IEnumerable<string?> Rendered(object? scope) =>
        scope is IEnumerable<KeyValuePair<string, object?>> properties
            ? properties.Select(property => property.Value?.ToString())
            : [scope?.ToString()];

    // ── the session store fails ──────────────────────────────────────────────────────────────────

    [Test]
    public async Task SessionStoreDown_ShouldBe503_WithRetryAfter()
    {
        using var client = AdminBff.Client(_bffWithRedisDown, "any-session-id");

        var response = await client.GetAsync("/api/admin/systems");

        await AdminBff.ShouldBeProblem(response, HttpStatusCode.ServiceUnavailable, "General.ServiceUnavailable");
        response.Headers.RetryAfter!.Delta.Should().Be(GlobalExceptionHandler.TransientFailureRetryAfter);
    }

    [Test]
    public async Task Ready_WithTheSessionStoreDown_ShouldBeUnready_ButAlive()
    {
        using var client = AdminBff.Client(_bffWithRedisDown);

        var ready = await client.GetAsync("/ready");
        var health = await client.GetAsync("/health");

        await AdminBff.ShouldBeProblem(ready, HttpStatusCode.ServiceUnavailable, "General.ServiceUnavailable");
        health.StatusCode.Should().Be(HttpStatusCode.OK, "liveness never depends on a dependency");
    }
}
