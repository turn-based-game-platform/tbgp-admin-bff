using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Platform.Shared.Bff;
using Platform.Shared.Testing;
using TurnBasedGame.AdminBffService.Api;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The admin app signs in anew each time: its sign-in asks the Identity Service for a sign-in made there and then — the
/// admin's own step, never a sign-in the Identity Service already holds — and refuses one made before it started. The real
/// host over HTTP, its sign-in against the protocol-level stand-in for the Identity Service (<see cref="FakeIdentityServer"/>);
/// how the package asks and checks is proven in the package.
/// </summary>
[TestFixture]
public sealed class SignInTests
{
    private static WebApplicationFactory<Program> Bff => TestEnvironment.Bff;
    private static FakeIdentityServer Identity => TestEnvironment.Identity;

    [SetUp]
    public void SetUp()
    {
        Identity.Reset();
        TestEnvironment.Components.Reset();

        // An account of this fixture's own, so its sessions sit under keys no other fixture takes.
        Identity.Subject = Guid.CreateVersion7().ToString();
        Identity.AccessTokenAtSignIn = AdminBff.AdminAccessToken;
    }

    [Test]
    public async Task TheSignIn_ShouldAskTheIdentityServiceForASignInMadeAnew()
    {
        TestLog.Arrange("a browser without a session");
        using var browser = AdminBff.Client(Bff);

        TestLog.Act("the browser goes through the sign-in; the Identity Service signs the admin in there and then");
        var callback = await SignInAsync(browser);
        var opened = await browser.GetAsync("/api/admin/accounts");

        TestLog.Assert("a sign-in made anew was asked for; the app's root, and a session that opens the API");
        Identity.AuthorizationPrompts.Should().Equal("login");
        callback.Headers.Location!.OriginalString.Should().Be("/");
        (await SessionOfAsync(callback)).Should().NotBeNull();
        opened.StatusCode.Should().Be(HttpStatusCode.OK, await opened.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task ASignInTheIdentityServiceHeldFromBefore_ShouldBeRefused()
    {
        TestLog.Arrange("the Identity Service answering with a sign-in the admin made an hour ago");
        Identity.SignedInAt = TimeProvider.System.GetUtcNow().AddHours(-1);
        using var browser = AdminBff.Client(Bff);

        TestLog.Act("the browser goes through the sign-in");
        var callback = await SignInAsync(browser);

        TestLog.Assert("refused, naming why at the app's root; no session");
        callback.Headers.Location!.OriginalString.Should().Be(
            $"/?{BffEndpoints.SignInErrorParameter}={BffEndpoints.SignInFailed}");
        (await SessionOfAsync(callback)).Should().BeNull();
    }

    /// <summary>
    /// The whole sign-in as the browser goes through it: the BFF's <c>/login</c>, the Identity Service's authorize page,
    /// back to the BFF's <c>/signin-oidc</c>. The BFF's last answer.
    /// </summary>
    private static async Task<HttpResponseMessage> SignInAsync(HttpClient browser)
    {
        // The Identity Service's pages, as the browser reaches them: their redirects are read, not followed.
        using var identityPage = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });

        var login = await browser.GetAsync("/login");
        login.StatusCode.Should().Be(HttpStatusCode.Redirect, await login.Content.ReadAsStringAsync());
        var authorized = await identityPage.GetAsync(login.Headers.Location);
        authorized.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return await browser.GetAsync(authorized.Headers.Location);
    }

    /// <summary>The session whose secret the answer's session cookie carries, or null — no such cookie, or no session.</summary>
    private static async Task<BffSession?> SessionOfAsync(HttpResponseMessage answer)
    {
        var cookie = $"{AdminBffApplication.Definition.SessionCookieName}=";
        var secret = answer.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.Select(setCookie => setCookie.Split(';')[0])
                .SingleOrDefault(value => value.StartsWith(cookie, StringComparison.Ordinal))?[cookie.Length..]
            : null;
        if (string.IsNullOrEmpty(secret))
        {
            return null;
        }

        using var scope = Bff.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISessionStore>().GetAsync(SessionSecret.StoreKeyOf(secret));
    }
}
