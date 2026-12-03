using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;
using Platform.Shared.Bff;
using Platform.Shared.Testing;
using StackExchange.Redis;
using TurnBasedGame.AdminBffService.Api;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// What the Admin BFF adds to the platform's BFF package, over HTTP — the real host against a real Redis, its sign-in
/// against a protocol-level stand-in for the Identity Service (<see cref="FakeIdentityServer"/>), the proxied services
/// played by <see cref="FakeComponents"/>: an admin session on every route of its own (no session → 401, a player →
/// 403), who may call what, every admin endpoint of the services reachable, the notification hub, its names in Redis
/// and its cookie, its limits, and a query kept out of its log. The package's own mechanics — the sign-in, the session,
/// the refresh, the sign-out — are proven in the package.
/// </summary>
[TestFixture]
public sealed class BffAccessTests
{
    private static WebApplicationFactory<Program> Bff => TestEnvironment.Bff;
    private static FakeIdentityServer Identity => TestEnvironment.Identity;
    private static FakeComponents Components => TestEnvironment.Components;

    [SetUp]
    public void SetUp()
    {
        Identity.Reset();
        Components.Reset();
    }

    // ── an admin session is required by default ──────────────────────────────────────────────────

    [TestCase("/api/admin/accounts")]
    [TestCase("/api/admin/systems")]
    [TestCase("/api/no-such-route")]
    [TestCase("/hubs/notifications/negotiate")]
    public async Task Anonymous_ShouldBe401_WithAProblemBody(string path)
    {
        using var client = AdminBff.Client(Bff);

        var response = await client.GetAsync(path);

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "General.Unauthorized");
        Components.Forwarded.Should().BeEmpty();
    }

    [TestCase("/api/admin/accounts")]
    [TestCase("/api/admin/systems")]
    [TestCase("/hubs/notifications/negotiate")]
    public async Task Player_ShouldBe403_AndNotReachTheService(string path)
    {
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.PlayerAccessToken));

        var response = await client.GetAsync(path);

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "General.Forbidden");
        Components.Forwarded.Should().BeEmpty();
    }

    [TestCase("/health")]
    [TestCase("/ready")]
    [TestCase("/version")]
    [TestCase("/openapi/v1.json")]
    public async Task ProcessEndpoints_ShouldStayAnonymous(string path)
    {
        using var client = AdminBff.Client(Bff);

        var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    // The test host publishes the API document, as a deployment that turns it on does.
    [Test]
    public void TheRoutesAnyoneMayCall_ShouldBeTheSignInFlowTheProbesAndTheApiDocument()
    {
        var open = RouteAccess.Of(Bff.Services).Where(route => route.Anonymous).Select(route => route.Route);

        open.Should().BeEquivalentTo(
            "GET /login", "GET /signin-oidc", "POST /logout", "GET /signout-callback-oidc", "GET /health", "GET /ready", "GET /version",
            "GET /openapi/{documentName}.json",
            "GET /scalar/{documentName?}", "GET /scalar/scalar.js", "GET /scalar/scalar.aspnetcore.js", "GET /scalar/favicon.svg");
    }

    // ── the names a deployment already holds ─────────────────────────────────────────────────────

    // The cookie and the key ring keep the names a deployment holds — its admins' browsers the one, its Redis the other.
    // The sessions' keys are the package's (…:sessions:…).
    [Test]
    public async Task TheSessionsTheKeyRingAndTheCookie_ShouldKeepTheNamesADeploymentHolds()
    {
        TestLog.Arrange("an admin's session, and a sign-in started — its state protected by the key ring");
        var secret = await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken);
        using (var client = AdminBff.Client(Bff))
        {
            (await client.GetAsync("/login")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        }

        TestLog.Act("the browser calls the API with the session's cookie");
        using var browser = AdminBff.Client(Bff, secret);
        var response = await browser.GetAsync("/api/admin/accounts");

        TestLog.Assert("the cookie tbgp.admin.session opens it; the session and the key ring are under admin-bff in Redis");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        AdminBffApplication.Definition.SessionCookieName.Should().Be("tbgp.admin.session");
        var redis = Bff.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        (await redis.KeyExistsAsync($"admin-bff:sessions:{SessionSecret.StoreKeyOf(secret)}")).Should().BeTrue();
        (await redis.ListRangeAsync("admin-bff:data-protection:keys")).Should().NotBeEmpty();
    }

    // ── removed endpoints ────────────────────────────────────────────────────────────────────────

    [TestCase("/api/admin/dashboard")]
    [TestCase("/api/admin/version")]
    [TestCase("/api/admin/players")]
    public async Task RemovedEndpoint_ShouldBe404(string path)
    {
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken));

        var response = await client.GetAsync(path);

        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "General.NotFound");
    }

    // ── every admin endpoint is reachable ────────────────────────────────────────────────────────

    // Every admin endpoint of the services, as the admin SPA calls it: a route left out here answers 404.
    [TestCase("GET", "/api/admin/accounts", "identity", "/admin/accounts")]
    [TestCase("POST", "/api/admin/accounts/42/ban", "identity", "/admin/accounts/42/ban")]
    [TestCase("POST", "/api/admin/accounts/42/unban", "identity", "/admin/accounts/42/unban")]
    [TestCase("POST", "/api/admin/accounts/42/deactivate", "identity", "/admin/accounts/42/deactivate")]
    [TestCase("POST", "/api/admin/accounts/42/reactivate", "identity", "/admin/accounts/42/reactivate")]
    [TestCase("POST", "/api/admin/accounts/42/grant-admin", "identity", "/admin/accounts/42/grant-admin")]
    [TestCase("POST", "/api/admin/accounts/42/revoke-admin", "identity", "/admin/accounts/42/revoke-admin")]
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
        var first = await client.GetAsync("/api/admin/accounts");
        var second = await client.GetAsync("/api/admin/accounts");
        var third = await client.GetAsync("/api/admin/accounts");

        TestLog.Assert("two pass, the third is refused and told when to come back");
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        await third.ShouldBeProblemAsync(HttpStatusCode.TooManyRequests, "General.TooManyRequests");
        third.Headers.RetryAfter.Should().NotBeNull();
    }

    // ── a query stays out of the log ─────────────────────────────────────────────────────────────

    // A query is the admin's: a registry's search text, its filters, the hub's connection. The log names a request by
    // its path; the proxy's own lines ("Proxying to" the address with its query) start at Warning.
    [Test]
    public async Task AProxiedRequest_ShouldWriteNoLineCarryingItsQuery()
    {
        TestLog.Arrange("a signed-in admin");
        using var client = AdminBff.Client(Bff, await AdminBff.SeedSessionAsync(Bff, AdminBff.AdminAccessToken));
        var text = $"searched-{Guid.CreateVersion7():N}";

        TestLog.Act("the admin searches the registry of accounts by a text");
        var response = await client.GetAsync($"/api/admin/accounts?q={text}");

        TestLog.Assert("the search reached the Identity Service with its text; no line of the log carries it");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Components.Forwarded.Should().Equal(new ForwardedRequest(
            "identity", "GET", $"/admin/accounts?q={text}", $"Bearer {AdminBff.AdminAccessToken}"));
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
}
