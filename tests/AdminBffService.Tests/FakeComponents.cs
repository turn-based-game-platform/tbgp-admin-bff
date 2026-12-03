using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using Platform.Shared.Web;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// A stand-in for the platform's components on one real port, each under its own path prefix — a component's
/// base address is <see cref="UrlOf"/>. It serves the process endpoints the systems overview reads, in the wire
/// format of the platform libraries: <c>/version</c> and <c>/ready</c>, the latter in the state a test sets
/// (<see cref="SetReadiness"/>). Any other path is an echo that records what the proxy forwarded.
/// </summary>
public sealed class FakeComponents(WebApplication app) : FakeServer(app)
{
    public const string Version = "1.2.3";

    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();

    private readonly ConcurrentDictionary<string, FakeReadiness> _readiness = new();

    /// <summary>The requests the proxy forwarded to a component (anything but its process endpoints).</summary>
    public ConcurrentQueue<ForwardedRequest> Forwarded { get; } = new();

    public static Task<FakeComponents> StartAsync() => StartAsync(app => new FakeComponents(app));

    /// <summary>The base address of one component, e.g. <c>http://127.0.0.1:51234/chat</c>.</summary>
    public string UrlOf(string component) => new Uri(BaseAddress, component).AbsoluteUri;

    /// <summary>How the component answers from now on; every component starts <see cref="FakeReadiness.Ready"/>.</summary>
    public void SetReadiness(string component, FakeReadiness readiness) => _readiness[component] = readiness;

    public void Reset()
    {
        _readiness.Clear();
        Forwarded.Clear();
    }

    private FakeReadiness ReadinessOf(string component)
        => _readiness.TryGetValue(component, out var readiness) ? readiness : FakeReadiness.Ready;

    protected override void MapEndpoints()
    {
        // The components' API documents, which the BFF's own reads, each under its component's path: none names an
        // operation — the BFF's document is checked for its own routes here, the services' are proven to merge in the
        // platform's package.
        App.MapGet("/{component}" + OpenApiExtensions.DocumentPath, () => Results.Text(
            """{ "openapi": "3.1.1", "info": { "title": "A component", "version": "1.0.0" }, "paths": { } }""",
            "application/json"));
        App.MapGet("/{component}/version", (string component, HttpContext http) =>
            ReadinessOf(component) == FakeReadiness.Down
                ? Abort(http)
                : Results.Json(new PlatformVersionInfo(component, Version, "abc1234", null, "Testing"), Json));

        App.MapGet("/{component}/ready", (string component, HttpContext http) => ReadinessOf(component) switch
        {
            FakeReadiness.Ready => Results.Json(
                new ReadinessReport("ready", [new("postgres", ReadinessCheckStatus.Healthy)]), Json),
            FakeReadiness.Degraded => Results.Json(
                new ReadinessReport("degraded",
                    [new("masstransit-bus", ReadinessCheckStatus.Degraded), new("postgres", ReadinessCheckStatus.Healthy)]),
                Json),
            FakeReadiness.Unready => Results.Json(
                new
                {
                    type = "https://tools.ietf.org/html/rfc9110#section-15.6.4",
                    title = "Not ready",
                    status = StatusCodes.Status503ServiceUnavailable,
                    errorCode = "General.ServiceUnavailable",
                    traceId = "00000000000000000000000000000001",
                    checks = new[] { new ReadinessCheck("postgres", ReadinessCheckStatus.Unhealthy) }
                },
                Json,
                "application/problem+json",
                StatusCodes.Status503ServiceUnavailable),
            _ => Abort(http)
        });

        App.Map("/{component}/{**path}", (string component, string? path, HttpRequest request) =>
        {
            Forwarded.Enqueue(new ForwardedRequest(
                component, request.Method, $"/{path}{request.QueryString}", request.Headers.Authorization.ToString()));
            return Results.Json(new { component });
        });
    }

    // A component that is down: the connection is dropped without an answer.
    private static IResult Abort(HttpContext http)
    {
        http.Abort();
        return Results.Empty;
    }
}

/// <summary>How a <see cref="FakeComponents"/> component answers.</summary>
public enum FakeReadiness
{
    Ready,
    Degraded,
    Unready,
    Down
}

/// <summary>One request the proxy forwarded: to which component, the method, the path under the component with its
/// query and the Authorization header it carried.</summary>
public sealed record ForwardedRequest(string Component, string Method, string Path, string Authorization);
