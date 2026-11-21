using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// Every request reaches the BFF from the edge proxy at <see cref="Address"/>, as behind nginx. The test server has no
/// network connection of its own, so the proxy's address is set on the connection before anything else runs.
/// </summary>
public sealed class EdgeProxy : IStartupFilter
{
    public static readonly IPAddress Address = IPAddress.Parse("10.0.0.5");

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            context.Connection.RemoteIpAddress = Address;
            return nextMiddleware(context);
        });
        next(app);
    };
}
