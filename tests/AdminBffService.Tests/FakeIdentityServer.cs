using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// A stand-in for the Identity Service as the authority, on a real port, speaking just enough OpenID Connect for
/// the BFF's OpenIddict client — discovery, token (refresh grant), revocation. Tests choose how the token
/// endpoint answers and read what reached the server. The Identity Service as a proxied downstream is played by
/// <see cref="FakeComponents"/>.
/// </summary>
public sealed class FakeIdentityServer : IAsyncDisposable
{
    public const string RefreshedAccessToken = "access-refreshed";
    public const string RotatedRefreshToken = "refresh-rotated";

    private readonly WebApplication _app;

    private FakeIdentityServer(WebApplication app) => _app = app;

    /// <summary>The server's base address, e.g. <c>http://127.0.0.1:51234/</c>.</summary>
    public Uri BaseAddress { get; private set; } = null!;

    /// <summary>When true the token endpoint rejects every refresh token with <c>invalid_grant</c>.</summary>
    public bool RejectRefreshTokens { get; set; }

    /// <summary>The refresh tokens the BFF presented to the token endpoint.</summary>
    public ConcurrentQueue<string> RefreshRequests { get; } = new();

    /// <summary>The tokens the BFF revoked.</summary>
    public ConcurrentQueue<string> RevokedTokens { get; } = new();

    public static async Task<FakeIdentityServer> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        var app = builder.Build();
        var server = new FakeIdentityServer(app);
        server.MapEndpoints();

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features
            .GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
        server.BaseAddress = new Uri(address + "/");
        return server;
    }

    public void Reset()
    {
        RejectRefreshTokens = false;
        RefreshRequests.Clear();
        RevokedTokens.Clear();
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    private void MapEndpoints()
    {
        _app.MapGet("/.well-known/openid-configuration", () => Results.Json(new Dictionary<string, object>
        {
            ["issuer"] = BaseAddress.AbsoluteUri,
            ["authorization_endpoint"] = new Uri(BaseAddress, "connect/authorize").AbsoluteUri,
            ["token_endpoint"] = new Uri(BaseAddress, "connect/token").AbsoluteUri,
            ["revocation_endpoint"] = new Uri(BaseAddress, "connect/revoke").AbsoluteUri,
            ["jwks_uri"] = new Uri(BaseAddress, ".well-known/jwks").AbsoluteUri,
            ["grant_types_supported"] = new[] { "authorization_code", "refresh_token" },
            ["response_types_supported"] = new[] { "code" },
            ["response_modes_supported"] = new[] { "query", "form_post" },
            ["code_challenge_methods_supported"] = new[] { "S256" },
            ["token_endpoint_auth_methods_supported"] = new[] { "client_secret_basic", "client_secret_post" },
            ["revocation_endpoint_auth_methods_supported"] = new[] { "client_secret_basic", "client_secret_post" },
            ["subject_types_supported"] = new[] { "public" },
            ["id_token_signing_alg_values_supported"] = new[] { "RS256" }
        }));

        // A real (if unused) signing key: the client loads the key set together with the configuration.
        using var rsa = RSA.Create(2048);
        var key = rsa.ExportParameters(includePrivateParameters: false);
        var jwks = new
        {
            keys = new[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    alg = "RS256",
                    kid = "fake-identity",
                    n = Base64Url.EncodeToString(key.Modulus),
                    e = Base64Url.EncodeToString(key.Exponent)
                }
            }
        };
        _app.MapGet("/.well-known/jwks", () => Results.Json(jwks));

        _app.MapPost("/connect/token", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            RefreshRequests.Enqueue(form["refresh_token"].ToString());

            return RejectRefreshTokens
                ? Results.Json(
                    new { error = "invalid_grant", error_description = "The refresh token is no longer valid." },
                    statusCode: StatusCodes.Status400BadRequest)
                : Results.Json(new
                {
                    access_token = RefreshedAccessToken,
                    token_type = "Bearer",
                    expires_in = 3600,
                    refresh_token = RotatedRefreshToken
                });
        });

        _app.MapPost("/connect/revoke", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            RevokedTokens.Enqueue(form["token"].ToString());
            return Results.Ok();
        });
    }
}
