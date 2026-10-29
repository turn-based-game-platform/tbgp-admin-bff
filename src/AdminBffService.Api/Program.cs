using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using OpenIddict.Client;
using Platform.Shared.Caching;
using Platform.Shared.Security;
using Platform.Shared.Web;
using Serilog;
using TurnBasedGame.AdminBffService.Api;
using TurnBasedGame.AdminBffService.Api.Auth;
using TurnBasedGame.AdminBffService.Api.Proxy;
using TurnBasedGame.AdminBffService.Api.Systems;
using Yarp.ReverseProxy.Transforms;

LoggingExtensions.ConfigurePlatformBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.UsePlatformSerilog();

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddPlatformOpenApi();

    // The one platform JSON policy for every channel here — HTTP and the server-side session store. A
    // central override, if ever needed, goes here and nowhere else.
    builder.Services.AddPlatformJson();
    builder.Services.AddPlatformWeb();
    builder.Services.AddPlatformRateLimiting(builder.Configuration);

    // Strongly-typed BFF configuration (downstream URLs, auth, session).
    builder.Services.AddOptions<AdminBffOptions>()
        .Bind(builder.Configuration.GetSection(AdminBffOptions.SectionName))
        .ValidateOnStart();
    var bffOptions = builder.Configuration.GetSection(AdminBffOptions.SectionName).Get<AdminBffOptions>()
        ?? throw new InvalidOperationException("Bff configuration section is required.");

    // Platform release version (the product bundle) reported in the systems overview; separate from this
    // BFF's own build version. Source of truth is the platform BOM (release-train.md); set per deploy.
    builder.Services.AddOptions<PlatformOptions>()
        .Bind(builder.Configuration.GetSection(PlatformOptions.SectionName))
        .ValidateOnStart();

    // Shared Redis: one pooled connection serving IDistributedCache (server-side BFF
    // sessions, sliding expiration) and Redis's readiness check. Aspire injects
    // ConnectionStrings:redis; Redis:ConnectionString (appsettings) is the non-Aspire fallback.
    builder.Services.AddPlatformRedis(builder.Configuration);
    builder.Services.AddScoped<ISessionStore, RedisSessionStore>();
    // Scoped: TokenService depends on the scoped OpenIddictClientService.
    builder.Services.AddScoped<ITokenService, TokenService>();

    // The BFF session is the default authentication scheme, and an admin session is required everywhere by
    // default (the fallback policy covers the proxy routes, the hub and the BFF's own endpoints): no session →
    // 401, a session without the platform.admin scope → 403, decided by the platform's admin requirement on the
    // session token's scopes. The exceptions declare .AllowAnonymous(): the sign-in flow and the process's own
    // /health, /ready, /version. The OpenIddict client keeps its own scheme for the sign-in challenge.
    builder.Services.AddAuthentication(BffSessionAuthenticationHandler.SchemeName)
        .AddScheme<AuthenticationSchemeOptions, BffSessionAuthenticationHandler>(
            BffSessionAuthenticationHandler.SchemeName, configureOptions: null);
    builder.Services.AddPlatformAuthorization();
    var adminSessionPolicy = new AuthorizationPolicyBuilder(BffSessionAuthenticationHandler.SchemeName)
        .RequireAuthenticatedUser()
        .AddRequirements(new PlatformAdminRequirement())
        .Build();
    builder.Services.AddAuthorizationBuilder()
        .SetDefaultPolicy(adminSessionPolicy)
        .SetFallbackPolicy(adminSessionPolicy);

    // OpenIddict client: Authorization Code + PKCE against the Identity Service.
    builder.Services.AddOpenIddict()
        .AddClient(options =>
        {
            // The refresh grant is what the silent refresh of the session's access token uses.
            options.AllowAuthorizationCodeFlow()
                   .AllowRefreshTokenFlow();

            // Client-only BFF: no token database. State tokens are protected via
            // Data Protection (below), so token storage must be disabled.
            options.DisableTokenStorage();

            options.AddDevelopmentEncryptionCertificate()
                   .AddDevelopmentSigningCertificate();

            var aspNetCore = options.UseAspNetCore()
                .EnableRedirectionEndpointPassthrough();

            // Local dev runs over HTTP (identity on http://localhost); production
            // must keep the HTTPS transport requirement for the challenge flow.
            if (builder.Environment.IsDevelopment())
            {
                aspNetCore.DisableTransportSecurityRequirement();

                // The correlation cookie is marked Secure by default, so a browser
                // (or test client) over plain HTTP would never send it back, breaking
                // the state validation on /signin-oidc (OpenIddict error ID2129).
                aspNetCore.Configure(o => o.CookieBuilder.SecurePolicy = CookieSecurePolicy.None);
            }

            options.UseSystemNetHttp();

            // State tokens protected via Data Protection (no DB needed in the BFF).
            options.UseDataProtection();

            options.AddRegistration(new OpenIddictClientRegistration
            {
                Issuer = new Uri(bffOptions.Authority, UriKind.Absolute),
                ClientId = bffOptions.ClientId,
                ClientSecret = bffOptions.ClientSecret,
                RedirectUri = new Uri(bffOptions.RedirectUri, UriKind.Absolute),
                Scopes = { "openid", "profile", "offline_access", PlatformAdminRequirement.RequiredScope }
            });
        });

    // YARP reverse proxy with Bearer token propagation: the proxy pipeline obtains the session's token
    // (SessionAccessTokenMiddleware), the transform attaches it.
    var (routes, clusters) = ProxyConfig.Build(bffOptions);
    builder.Services.AddReverseProxy()
        .LoadFromMemory(routes, clusters)
        .AddTransforms(context => context.RequestTransforms.Add(new TokenPropagationTransform()));

    // The systems overview calls every component's /version and /ready.
    builder.Services.AddHttpClient(SystemsEndpoints.HttpClientName);

    var app = builder.Build();

    app.UsePlatformRequestLogging();

    // The error middleware first, so a failure anywhere below (the session store, the proxy, an endpoint) and
    // every bodyless error status (401, 403, 404, 429, 502) answer with the platform problem body.
    app.UsePlatformWeb();

    if (app.Environment.IsDevelopment())
    {
        app.UsePlatformSwagger();
    }

    app.UseAuthentication();
    app.UseAuthorization();
    app.UseMiddleware<CsrfHeaderMiddleware>();
    app.UsePlatformRateLimiting();

    app.MapAuthEndpoints();
    app.MapSystemsEndpoints();
    app.MapPlatformVersion("admin-bff");
    app.MapReverseProxy(proxy =>
    {
        proxy.UseMiddleware<SessionAccessTokenMiddleware>();
        proxy.UseSessionAffinity();
        proxy.UseLoadBalancing();
        proxy.UsePassiveHealthChecks();
    });

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");

    // Rethrow so the process exits with a failure code: swallowed, a crash at startup would look like a
    // clean exit, and the orchestrator would not restart the service.
    throw;
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>
/// Exposed for integration tests (WebApplicationFactory).
/// </summary>
public partial class Program { }
