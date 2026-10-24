using Microsoft.Extensions.Options;
using Platform.Shared.Web;
using TurnBasedGame.AdminBffService.Api.Auth;

namespace TurnBasedGame.AdminBffService.Api.Versioning;

/// <summary>
/// Composite admin version matrix: parallel calls to each downstream service's public
/// <c>GET /version</c>, merged into one payload. Served on demand and never cached —
/// a service's version is process metadata that only changes on redeploy. Uses timeout +
/// fallback: a service that is down is reported as unavailable rather than failing the
/// whole matrix (blueprint §16.3). Downstream <c>/version</c> is anonymous, so no token
/// is propagated. The admin BFF's own version is at its own <c>/version</c>.
/// </summary>
public static class VersionMatrixEndpoints
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static IEndpointRouteBuilder MapVersionMatrixEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/version", GetVersionMatrix).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> GetVersionMatrix(
        HttpContext httpContext,
        ITokenService tokenService,
        IHttpClientFactory httpClientFactory,
        IOptions<AdminBffOptions> options,
        CancellationToken ct)
    {
        // First-party composite: enforce platform.admin explicitly (the cookie principal has no
        // scope; proxied routes use TokenPropagationTransform). Downstream /version stays anonymous.
        var (_, error) = await AdminScope.ResolveAsync(httpContext, tokenService, ct);
        if (error is not null)
        {
            return error;
        }

        var bff = options.Value;
        var client = httpClientFactory.CreateClient("dashboard");

        var targets = new (string Service, string BaseUrl)[]
        {
            ("identity-service", bff.IdentityUrl),
            ("chat-service", bff.ChatUrl),
            ("game-service", bff.GameUrl),
            ("notification-service", bff.NotificationUrl)
        };

        var services = await Task.WhenAll(
            targets.Select(t => GetVersionAsync(client, t.Service, $"{t.BaseUrl}/version", ct)));

        var unavailable = services.Where(s => s.Version is null).Select(s => s.Service).ToList();

        var dto = new AdminVersionMatrixDto(
            services,
            Degraded: unavailable.Count > 0,
            UnavailableServices: unavailable);

        return Results.Ok(dto);
    }

    private static async Task<ServiceVersionDto> GetVersionAsync(HttpClient client, string service, string url, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(Timeout);

            var response = await client.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return new ServiceVersionDto(service, null);
            }

            var info = await response.Content.ReadFromJsonAsync<PlatformVersionInfo>(cancellationToken: cts.Token);
            return new ServiceVersionDto(service, info);
        }
        catch (Exception)
        {
            return new ServiceVersionDto(service, null);
        }
    }
}
