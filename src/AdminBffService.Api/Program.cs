using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpenIddict.Client;
using OpenIddict.Client.AspNetCore;
using Platform.Shared.Caching;
using Platform.Shared.Security;
using Platform.Shared.Web;
using Serilog;
using TurnBasedGame.AdminBffService.Api;
using TurnBasedGame.AdminBffService.Api.Auth;
using TurnBasedGame.AdminBffService.Api.Proxy;
using TurnBasedGame.AdminBffService.Api.Systems;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

// A container's health check runs this program with --healthcheck: it asks the running process's /ready and exits
// before anything below starts.
if (await ReadinessProbe.RunIfAskedAsync(args) is { } exitCode)
{
    return exitCode;
}

LoggingExtensions.ConfigurePlatformBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // First: the deployment's environment (addresses, connection strings, secrets) is the last configuration layer,
    // and every registration below reads its settings when it is added.
    builder.UsePlatformEnvironmentFile();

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
    builder.Services.AddSingleton<IValidateOptions<AdminBffOptions>, AdminBffOptionsValidator>();

    // Platform release version (the product bundle) reported in the systems overview; separate from this
    // BFF's own build version. The release gives it (Platform:Version); a start without it stops with the key's name.
    builder.Services.AddOptions<PlatformOptions>()
        .Bind(builder.Configuration.GetSection(PlatformOptions.SectionName))
        .Validate(
            options => !string.IsNullOrWhiteSpace(options.Version),
            $"{PlatformOptions.SectionName}:{nameof(PlatformOptions.Version)} is required.")
        .ValidateOnStart();

    // Shared Redis (ConnectionStrings:redis): one pooled connection serving IDistributedCache (server-side BFF
    // sessions, sliding expiration) and Redis's readiness check.
    builder.Services.AddPlatformRedis(builder.Configuration);
    builder.Services.AddScoped<ISessionStore, RedisSessionStore>();

    // The keys protecting a sign-in's state, on the same Redis: shared by every instance, kept across restarts.
    builder.Services.AddKeyRingInRedis();
    // The clock a session's token is judged by (a test registers its own); scoped TokenService: it depends on the
    // scoped OpenIddictClientService.
    builder.Services.TryAddSingleton(TimeProvider.System);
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

            // The client will not start without an encryption and a signing key, but with Data Protection (below) they
            // protect nothing: keys in memory, new at each start — no certificate to create, store or rotate.
            options.AddEphemeralEncryptionKey()
                   .AddEphemeralSigningKey();

            options.UseAspNetCore()
                .EnableRedirectionEndpointPassthrough();

            options.UseSystemNetHttp();

            // State tokens protected via Data Protection (no DB needed in the BFF).
            options.UseDataProtection();
        });

    // Read from the checked settings when the options are built, as the platform's own registrations do.
    builder.Services.AddOptions<OpenIddictClientOptions>()
        .Configure<IOptions<AdminBffOptions>>((client, settings) => client.Registrations.Add(new OpenIddictClientRegistration
        {
            Issuer = new Uri(settings.Value.Authority, UriKind.Absolute),
            ClientId = settings.Value.ClientId,
            ClientSecret = settings.Value.ClientSecret,
            RedirectUri = new Uri(settings.Value.RedirectUri, UriKind.Absolute),
            Scopes = { "openid", "profile", "offline_access", PlatformAdminRequirement.RequiredScope }
        }));

    // The BFF's own public address decides whether its sign-in runs over https. An https address keeps OpenIddict's
    // https requirement and its Secure correlation cookie; a local address over plain http (the local stack) lifts both —
    // a browser never sends a Secure cookie back over http, so the state check on /signin-oidc would fail (ID2129).
    builder.Services.AddOptions<OpenIddictClientAspNetCoreOptions>()
        .Configure<IOptions<AdminBffOptions>>((aspNetCore, settings) =>
        {
            // The correlation cookie only has to come back with the identity provider's redirect, a top-level GET (the
            // code arrives in the query): Lax is enough. OpenIddict's default, None, is for a form_post return, and a
            // browser drops a SameSite=None cookie that is not Secure — every sign-in over plain http would fail.
            aspNetCore.CookieBuilder.SameSite = SameSiteMode.Lax;

            if (!settings.Value.IsPublicAddressHttps)
            {
                aspNetCore.DisableTransportSecurityRequirement = true;
                aspNetCore.CookieBuilder.SecurePolicy = CookieSecurePolicy.None;
            }
        });

    // YARP reverse proxy with Bearer token propagation: the proxy pipeline obtains the session's token
    // (SessionAccessTokenMiddleware), the transform attaches it.
    builder.Services.AddReverseProxy()
        .AddTransforms(context => context.RequestTransforms.Add(new TokenPropagationTransform()));
    builder.Services.AddSingleton<IProxyConfigProvider>(services =>
    {
        var (routes, clusters) = ProxyConfig.Build(services.GetRequiredService<IOptions<AdminBffOptions>>().Value);
        return new InMemoryConfigProvider(routes, clusters);
    });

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

return 0;

/// <summary>
/// Exposed for integration tests (WebApplicationFactory).
/// </summary>
public partial class Program { }
