using OpenIddict.Client;
using Platform.Shared.Web;
using Serilog;
using TurnBasedGame.AdminBffService.Api;
using TurnBasedGame.AdminBffService.Api.Auth;
using TurnBasedGame.AdminBffService.Api.Dashboard;
using TurnBasedGame.AdminBffService.Api.Proxy;
using TurnBasedGame.AdminBffService.Api.Versioning;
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

    // Platform release version (the product bundle) reported in the admin version matrix; separate
    // from this BFF's own build version. Source of truth is the platform BOM (release-train.md); set per deploy.
    builder.Services.AddOptions<PlatformOptions>()
        .Bind(builder.Configuration.GetSection(PlatformOptions.SectionName))
        .ValidateOnStart();

    // Server-side BFF sessions in Redis (sliding expiration).
    // Aspire injects the real connection string via ConnectionStrings:redis; the
    // Redis:ConnectionString setting (appsettings) is the fallback for non-Aspire runs.
    var redisConnection = builder.Configuration.GetConnectionString("redis")
        ?? builder.Configuration["Redis:ConnectionString"]
        ?? throw new InvalidOperationException("Redis connection string is required.");
    builder.Services.AddStackExchangeRedisCache(options =>
        options.Configuration = redisConnection);
    builder.Services.AddScoped<ISessionStore, RedisSessionStore>();
    // Scoped: TokenService depends on the scoped OpenIddictClientService.
    builder.Services.AddScoped<ITokenService, TokenService>();

    // OpenIddict client: Authorization Code + PKCE against the Identity Service.
    builder.Services.AddOpenIddict()
        .AddClient(options =>
        {
            options.AllowAuthorizationCodeFlow();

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
                Scopes = { "openid", "profile", "offline_access", "platform.admin" }
            });
        });

    // YARP reverse proxy with Bearer token propagation + admin scope enforcement.
    var (routes, clusters) = ProxyConfig.Build(bffOptions);
    builder.Services.AddReverseProxy()
        .LoadFromMemory(routes, clusters)
        .AddTransforms(context =>
        {
            context.AddRequestTransform(async ctx =>
            {
                var transform = ctx.HttpContext.RequestServices
                    .GetRequiredService<TokenPropagationTransform>();
                await transform.ApplyAsync(ctx);
            });
        });
    builder.Services.AddScoped<TokenPropagationTransform>();

    builder.Services.AddHttpClient("dashboard");

    var app = builder.Build();

    if (app.Environment.IsDevelopment())
    {
        app.UsePlatformSwagger();
    }

    app.UsePlatformRequestLogging();

    app.UseAuthentication();
    app.UseAuthorization();
    app.UsePlatformRateLimiting();

    app.MapAuthEndpoints();
    app.MapDashboardEndpoints();
    app.MapVersionMatrixEndpoints();
    app.MapPlatformVersion("admin-bff");
    app.MapReverseProxy();

    app.UsePlatformWeb();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>
/// Exposed for integration tests (WebApplicationFactory).
/// </summary>
public partial class Program { }
