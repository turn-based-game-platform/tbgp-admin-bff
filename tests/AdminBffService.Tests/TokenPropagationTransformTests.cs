using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using TurnBasedGame.AdminBffService.Api.Auth;
using TurnBasedGame.AdminBffService.Api.Proxy;
using Yarp.ReverseProxy.Transforms;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// Unit tests for the admin token propagation transform. Verifies the
/// <c>platform.admin</c> scope is enforced before proxying (403 without it) and
/// that the Bearer token is attached when the scope is present.
/// </summary>
[TestFixture]
public sealed class TokenPropagationTransformTests
{
    [Test]
    public async Task ApplyAsync_without_admin_scope_should_return_403()
    {
        var tokenService = Substitute.For<ITokenService>();
        tokenService.GetFreshAccessTokenAsync("session-1", Arg.Any<CancellationToken>())
            .Returns(CreateToken(admin: false));

        var transform = new TokenPropagationTransform(tokenService);

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["Cookie"] = $"{AuthEndpoints.SessionCookieName}=session-1";

        var context = new RequestTransformContext
        {
            HttpContext = httpContext,
            ProxyRequest = new HttpRequestMessage()
        };

        await transform.ApplyAsync(context);

        httpContext.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        context.ProxyRequest.Headers.Authorization.Should().BeNull();
    }

    [Test]
    public async Task ApplyAsync_with_admin_scope_should_attach_bearer_token()
    {
        var tokenService = Substitute.For<ITokenService>();
        tokenService.GetFreshAccessTokenAsync("session-1", Arg.Any<CancellationToken>())
            .Returns(CreateToken(admin: true));

        var transform = new TokenPropagationTransform(tokenService);

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["Cookie"] = $"{AuthEndpoints.SessionCookieName}=session-1";

        var context = new RequestTransformContext
        {
            HttpContext = httpContext,
            ProxyRequest = new HttpRequestMessage()
        };

        await transform.ApplyAsync(context);

        context.ProxyRequest.Headers.Authorization.Should().NotBeNull();
        context.ProxyRequest.Headers.Authorization!.Scheme.Should().Be("Bearer");
    }

    [Test]
    public async Task ApplyAsync_without_cookie_should_return_401()
    {
        var tokenService = Substitute.For<ITokenService>();
        var transform = new TokenPropagationTransform(tokenService);

        var httpContext = new DefaultHttpContext();
        var context = new RequestTransformContext
        {
            HttpContext = httpContext,
            ProxyRequest = new HttpRequestMessage()
        };

        await transform.ApplyAsync(context);

        httpContext.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
    }

    private static string CreateToken(bool admin)
    {
        var claims = new List<Claim>
        {
            new("sub", Guid.CreateVersion7().ToString())
        };

        if (admin)
        {
            claims.Add(new Claim("scope", "openid profile platform.admin"));
        }
        else
        {
            claims.Add(new Claim("scope", "openid profile"));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef"));
        var token = new JwtSecurityToken(
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}