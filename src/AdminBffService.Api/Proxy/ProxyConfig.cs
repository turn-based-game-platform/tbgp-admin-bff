using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace TurnBasedGame.AdminBffService.Api.Proxy;

/// <summary>
/// Builds YARP route/cluster configuration for the Admin BFF (spec §6.3). All
/// routes proxy to admin endpoints of the Identity/Chat/Game services and the
/// Notification SignalR hub (admin:monitoring group). Every route needs an admin
/// session (the default authorization policy); the Bearer access token is attached
/// downstream by the <see cref="TokenPropagationTransform"/>.
/// </summary>
public static class ProxyConfig
{
    public static (IReadOnlyList<RouteConfig> Routes, IReadOnlyList<ClusterConfig> Clusters) Build(AdminBffOptions options)
    {
        var routes = new List<RouteConfig>
        {
            // Identity: admin player actions now live under /admin/players — strip only /api.
            Route("identity", "/api/admin/players/{id}/ban", "identity-ban", stripPrefix: "/api", methods: ["POST"]),
            Route("identity", "/api/admin/players/{id}/unban", "identity-unban", stripPrefix: "/api", methods: ["POST"]),
            Route("identity", "/api/admin/players/{id}/reactivate", "identity-reactivate", stripPrefix: "/api", methods: ["POST"]),
            // Identity: admin list + email templates keep the /admin prefix — strip /api.
            Route("identity", "/api/admin/players", "identity-admin-players", stripPrefix: "/api", methods: ["GET"]),
            Route("identity", "/api/admin/email-templates/{**catch-all}", "identity-email-templates", stripPrefix: "/api"),
            // Chat admin endpoints keep the /admin prefix — strip /api.
            Route("chat", "/api/admin/conversations/{**catch-all}", "chat", stripPrefix: "/api"),
            // Game admin endpoints keep the /admin prefix — strip /api.
            Route("game", "/api/admin/sessions/{**catch-all}", "game", stripPrefix: "/api"),
            // The whole hub path: a SignalR client negotiates (/hubs/notifications/negotiate) before it connects.
            Route("notification", "/hubs/notifications/{**catch-all}", "notification")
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

    private static RouteConfig Route(string clusterId, string path, string routeId, string? stripPrefix = null, string[]? methods = null)
    {
        var route = new RouteConfig
        {
            RouteId = routeId,
            ClusterId = clusterId,
            Match = new RouteMatch
            {
                Path = path,
                Methods = methods
            }
        };

        return stripPrefix is null
            ? route
            : route.WithTransformPathRemovePrefix(stripPrefix);
    }

    private static ClusterConfig Cluster(string id, string destination) => new()
    {
        ClusterId = id,
        Destinations = new Dictionary<string, DestinationConfig>
        {
            [id] = new() { Address = destination }
        }
    };
}
