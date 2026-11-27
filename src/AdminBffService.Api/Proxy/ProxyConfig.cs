using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace TurnBasedGame.AdminBffService.Api.Proxy;

/// <summary>
/// Builds YARP route/cluster configuration for the Admin BFF. All
/// routes proxy to admin endpoints of the Identity/Chat/Game services and the
/// Notification SignalR hub (admin:monitoring group). Every route needs an admin
/// session (the default authorization policy); the Bearer access token is attached
/// downstream by the <see cref="TokenPropagationTransform"/>.
/// </summary>
public static class ProxyConfig
{
    /// <summary>
    /// The largest body of an email template's create or change, in bytes: the Identity Service's own limit of those
    /// routes (an email's HTML with its styles inlined) — so the BFF lets through what the service takes. Every other
    /// route keeps the platform's default.
    /// </summary>
    public const long EmailTemplateBodyBytes = 256 * 1024;

    public static (IReadOnlyList<RouteConfig> Routes, IReadOnlyList<ClusterConfig> Clusters) Build(AdminBffOptions options)
    {
        var routes = new List<RouteConfig>
        {
            // Identity: the registry and every admin action on a player keep the /admin prefix — strip /api.
            Route("identity", "/api/admin/players/{**catch-all}", "identity-admin-players", stripPrefix: "/api"),
            // Identity: deactivation is one endpoint with the player's own, under /players — strip /api/admin.
            Route("identity", "/api/admin/players/{id}/deactivate", "identity-deactivate", stripPrefix: "/api/admin", methods: ["POST"]),
            // Identity: the email templates keep the /admin prefix — strip /api; a template's HTML is the one body past
            // the platform's default.
            Route("identity", "/api/admin/email-templates/{**catch-all}", "identity-email-templates", stripPrefix: "/api")
                with { MaxRequestBodySize = EmailTemplateBodyBytes },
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
