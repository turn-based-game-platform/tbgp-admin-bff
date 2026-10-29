using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Api.Systems;

/// <summary>
/// <c>GET /api/admin/systems</c> — the one aggregate the Admin BFF keeps, operational rather than domain data:
/// the platform version plus the version (<c>/version</c>) and readiness (<c>/ready</c>) of every deployable
/// component. The BFF calls the components itself, in parallel, each call bounded by <see cref="CallTimeout"/>,
/// so the admin SPA never learns the service topology; a component that does not answer is reported as such and
/// never fails the overview. The Admin BFF reads its own version and readiness in-process — the same checks its
/// own <c>/ready</c> runs. Admins only, like every route here (the default authorization policy); never cached.
/// </summary>
public static class SystemsEndpoints
{
    public const string HttpClientName = "systems";

    private const string SelfName = "admin-bff";

    // The status the platform's /ready writes while a soft dependency fails.
    private const string DegradedStatus = "degraded";

    // How long one call to a component may take — above the platform's 3 s bound on each readiness check.
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);

    public static IEndpointRouteBuilder MapSystemsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/systems", GetSystemsOverview).WithTags("Systems");
        return app;
    }

    private static async Task<IResult> GetSystemsOverview(
        IHttpClientFactory httpClientFactory,
        HealthCheckService healthChecks,
        JsonSerializerOptions jsonOptions,
        IOptions<AdminBffOptions> options,
        IOptions<PlatformOptions> platformOptions,
        IHostEnvironment environment,
        CancellationToken ct)
    {
        var bff = options.Value;
        var client = httpClientFactory.CreateClient(HttpClientName);
        var remote = new (string Name, string BaseUrl)[]
        {
            ("identity-service", bff.IdentityUrl),
            ("chat-service", bff.ChatUrl),
            ("game-service", bff.GameUrl),
            ("notification-service", bff.NotificationUrl),
            ("user-bff", bff.UserBffUrl)
        };

        var components = await Task.WhenAll(remote
            .Select(component => GetComponentAsync(client, jsonOptions, component.Name, component.BaseUrl, ct))
            .Append(GetSelfAsync(healthChecks, environment.EnvironmentName, ct)));

        return Results.Ok(new SystemsOverviewDto(
            platformOptions.Value.Version,
            components,
            Degraded: components.Any(component => component.Health != ComponentHealth.Ready)));
    }

    private static async Task<ComponentStatusDto> GetComponentAsync(
        HttpClient client, JsonSerializerOptions jsonOptions, string name, string baseUrl, CancellationToken ct)
    {
        var version = GetVersionAsync(client, jsonOptions, $"{baseUrl}/version", ct);
        var readiness = GetReadinessAsync(client, jsonOptions, $"{baseUrl}/ready", ct);
        await Task.WhenAll(version, readiness);

        var (health, checks) = await readiness;
        return new ComponentStatusDto(name, await version, health, checks);
    }

    private static async Task<PlatformVersionInfo?> GetVersionAsync(
        HttpClient client, JsonSerializerOptions jsonOptions, string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(CallTimeout);
        try
        {
            using var response = await client.GetAsync(url, timeout.Token);
            return response.IsSuccessStatusCode
                ? await ReadAsync<PlatformVersionInfo>(response, jsonOptions, timeout.Token)
                : null;
        }
        catch (Exception ex) when (DidNotAnswer(ex, ct))
        {
            return null;
        }
    }

    // 200 → ready, or degraded when the body says so; any other status → unready (a 503 lists the checks in its
    // problem body); no answer → unreachable. The status code is the contract, the body only refines it.
    private static async Task<(ComponentHealth Health, IReadOnlyList<ReadinessCheck> Checks)> GetReadinessAsync(
        HttpClient client, JsonSerializerOptions jsonOptions, string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(CallTimeout);
        try
        {
            using var response = await client.GetAsync(url, timeout.Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var report = await ReadAsync<ReadinessReport>(response, jsonOptions, timeout.Token);
                var health = report?.Status == DegradedStatus ? ComponentHealth.Degraded : ComponentHealth.Ready;
                return (health, report?.Checks ?? []);
            }

            var problem = await ReadAsync<NotReadyProblem>(response, jsonOptions, timeout.Token);
            return (ComponentHealth.Unready, problem?.Checks ?? []);
        }
        catch (Exception ex) when (DidNotAnswer(ex, ct))
        {
            return (ComponentHealth.Unreachable, []);
        }
    }

    private static async Task<ComponentStatusDto> GetSelfAsync(
        HealthCheckService healthChecks, string environment, CancellationToken ct)
    {
        var report = await healthChecks.CheckHealthAsync(ct);
        var checks = report.Entries
            .Select(entry => new ReadinessCheck(entry.Key, entry.Value.Status))
            .OrderBy(check => check.Name, StringComparer.Ordinal)
            .ToList();
        var health = report.Status switch
        {
            HealthStatus.Healthy => ComponentHealth.Ready,
            HealthStatus.Degraded => ComponentHealth.Degraded,
            _ => ComponentHealth.Unready
        };

        return new ComponentStatusDto(SelfName, SelfVersion(environment), health, checks);
    }

    // This BFF's own build version, from its assembly (stamped by CI as <version>+<gitSha>).
    private static PlatformVersionInfo SelfVersion(string environment)
    {
        var assembly = typeof(SystemsEndpoints).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";
        var (version, commit) = VersionExtensions.ParseInformationalVersion(informational);
        return new PlatformVersionInfo(SelfName, version, commit, null, environment);
    }

    // A body that is not the expected JSON is ignored: the status code already said what matters.
    private static async Task<T?> ReadAsync<T>(
        HttpResponseMessage response, JsonSerializerOptions jsonOptions, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(jsonOptions, ct);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    // The component did not answer: the connection was refused or reset, or nothing came within CallTimeout. The
    // admin's own request being aborted (ct) is not a component failure and propagates.
    private static bool DidNotAnswer(Exception ex, CancellationToken ct)
        => ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested);

    // The part of a not-ready component's 503 problem body this overview reads.
    private sealed record NotReadyProblem(IReadOnlyList<ReadinessCheck>? Checks);
}
