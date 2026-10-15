using Yarp.ReverseProxy.Configuration;

namespace TurnBasedGame.AdminBffService.Api.Proxy;

/// <summary>
/// Builds YARP route/cluster configuration for the Admin BFF (spec §6.3). All
/// routes proxy to admin endpoints of the Identity/Chat/Game services and the
/// Notification SignalR hub (admin:monitoring group). The Bearer access token is
/// attached downstream by the <see cref="TokenPropagationTransform"/>, which also
/// enforces the <c>platform.admin</c> scope before proxying.
/// </summary>
public static class ProxyConfig
{
    public static (IReadOnlyList<RouteConfig> Routes, IReadOnlyList<ClusterConfig> Clusters) Build(AdminBffOptions options)
    {
        var routes = new List<RouteConfig>
        {
            Route("identity", "/api/admin/players/{**catch-all}", "identity-players"),
            Route("identity", "/api/admin/email-templates/{**catch-all}", "identity-email-templates"),
            Route("chat", "/api/admin/conversations/{**catch-all}", "chat"),
            Route("game", "/api/admin/sessions/{**catch-all}", "game"),
            Route("notification", "/hubs/notifications", "notification")
        };

        var clusters = new List<ClusterConfig>
        {
            Cluster("identity", options.IdentityUrl),
            Cluster("chat", options.ChatUrl),
            Cluster("game", options.GameUrl),
            Cluster("notification", options.NotificationUrl)
        };

        return (routes, clusters);
    }

    private static RouteConfig Route(string clusterId, string path, string routeId) => new()
    {
        RouteId = routeId,
        ClusterId = clusterId,
        Match = new RouteMatch { Path = path }
    };

    private static ClusterConfig Cluster(string id, string destination) => new()
    {
        ClusterId = id,
        Destinations = new Dictionary<string, DestinationConfig>
        {
            [id] = new() { Address = destination }
        }
    };
}