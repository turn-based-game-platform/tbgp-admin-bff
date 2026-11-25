using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.AdminBffService.Api;
using TurnBasedGame.AdminBffService.Api.Proxy;
using Yarp.ReverseProxy.Configuration;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The one route that takes a body past the platform's default declares its own limit, and only it: the email
/// templates, which the Identity Service takes up to its own limit. Kestrel enforces the value the proxy hands it for
/// the route; the test host is no Kestrel, so this reads what each route declares.
/// </summary>
[TestFixture]
public sealed class RequestBodyLimitTests
{
    private static readonly IReadOnlyList<RouteConfig> Routes = ProxyConfig.Build(new AdminBffOptions
    {
        IdentityUrl = "http://identity",
        ChatUrl = "http://chat",
        GameUrl = "http://game",
        NotificationUrl = "http://notification",
        UserBffUrl = "http://user-bff",
        Authority = "http://identity",
        ClientId = "admin-bff",
        ClientSecret = "secret",
        RedirectUri = "http://admin.localhost/signin-oidc"
    }).Routes;

    [Test]
    public void EmailTemplates_ShouldTakeATemplatesHtml() =>
        Routes.Should().ContainSingle(r => r.Match.Path == "/api/admin/email-templates/{**catch-all}")
            .Which.MaxRequestBodySize.Should().Be(ProxyConfig.EmailTemplateBodyBytes);

    [Test]
    public void EveryOtherRoute_ShouldKeepThePlatformsDefault() =>
        Routes.Where(r => r.MaxRequestBodySize is not null).Select(r => r.Match.Path)
            .Should().BeEquivalentTo(["/api/admin/email-templates/{**catch-all}"]);
}
