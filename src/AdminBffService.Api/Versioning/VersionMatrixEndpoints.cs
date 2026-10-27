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
        IOptions<PlatformOptions> platformOptions,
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
            targets.Select(t => GetServiceStatusAsync(client, t.Service, t.BaseUrl, ct)));

        var dto = BuildMatrix(platformOptions.Value.Version, services);

        return Results.Ok(dto);
    }

    /// <summary>
    /// Assembles the matrix: the platform release version (the bundle) plus each component's own
    /// version, with the degraded flag and the services that did not answer. Separated for testing.
    /// </summary>
    public static AdminVersionMatrixDto BuildMatrix(string platformVersion, IReadOnlyList<ServiceStatusDto> services)
    {
        var unavailable = services.Where(s => s.Version is null).Select(s => s.Service).ToList();
        return new AdminVersionMatrixDto(platformVersion, services, Degraded: unavailable.Count > 0, UnavailableServices: unavailable);
    }

    // Per service: version (/version) and health (/ready) fanned out in parallel. Both are
    // anonymous operational endpoints, so no token is propagated.
    private static async Task<ServiceStatusDto> GetServiceStatusAsync(HttpClient client, string service, string baseUrl, CancellationToken ct)
    {
        var versionTask = GetVersionAsync(client, $"{baseUrl}/version", ct);
        var healthTask = GetHealthAsync(client, $"{baseUrl}/ready", ct);
        await Task.WhenAll(versionTask, healthTask);
        return new ServiceStatusDto(service, versionTask.Result, healthTask.Result);
    }

    private static async Task<PlatformVersionInfo?> GetVersionAsync(HttpClient client, string url, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(Timeout);

            var response = await client.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return await response.Content.ReadFromJsonAsync<PlatformVersionInfo>(cancellationToken: cts.Token);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // "healthy" = /ready 200; "unhealthy" = reachable but a dependency is failing (503);
    // "unreachable" = no answer in time.
    private static async Task<string> GetHealthAsync(HttpClient client, string url, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(Timeout);

            var response = await client.GetAsync(url, cts.Token);
            return response.IsSuccessStatusCode ? "healthy" : "unhealthy";
        }
        catch (Exception)
        {
            return "unreachable";
        }
    }
}
