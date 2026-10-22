using System.Net.Http.Headers;
using Microsoft.Extensions.Options;
using TurnBasedGame.AdminBffService.Api.Auth;

namespace TurnBasedGame.AdminBffService.Api.Dashboard;

/// <summary>
/// Composite admin dashboard endpoint: parallel calls to Identity (/admin/players)
/// and Game (/admin/sessions), merged into a single payload. Uses timeout + fallback
/// — a failing downstream service degrades gracefully (blueprint §16.3).
/// </summary>
public static class DashboardEndpoints
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/dashboard", GetDashboard).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> GetDashboard(
        HttpContext httpContext,
        ITokenService tokenService,
        IHttpClientFactory httpClientFactory,
        IOptions<AdminBffOptions> options,
        CancellationToken ct)
    {
        var sessionId = httpContext.Request.Cookies[AuthEndpoints.SessionCookieName];
        if (sessionId is null)
        {
            return Results.Unauthorized();
        }

        var accessToken = await tokenService.GetFreshAccessTokenAsync(sessionId, ct);
        if (accessToken is null)
        {
            return Results.Unauthorized();
        }

        var client = httpClientFactory.CreateClient("dashboard");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var bff = options.Value;
        var playersTask = GetJsonAsync(client, $"{bff.IdentityUrl}/admin/players", ct);
        var sessionsTask = GetJsonAsync(client, $"{bff.GameUrl}/admin/sessions", ct);

        await Task.WhenAll(playersTask, sessionsTask);

        var unavailable = new List<string>();
        if (playersTask.Result is null)
        {
            unavailable.Add("identity");
        }

        if (sessionsTask.Result is null)
        {
            unavailable.Add("game");
        }

        var dto = new AdminDashboardDto(
            playersTask.Result,
            sessionsTask.Result,
            Degraded: unavailable.Count > 0,
            UnavailableServices: unavailable);

        return Results.Ok(dto);
    }

    private static async Task<object?> GetJsonAsync(HttpClient client, string url, CancellationToken ct)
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

            return await response.Content.ReadFromJsonAsync<object>(cancellationToken: cts.Token);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
