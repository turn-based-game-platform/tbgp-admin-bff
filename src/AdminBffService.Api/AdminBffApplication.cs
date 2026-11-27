using Platform.Shared.Bff;

namespace TurnBasedGame.AdminBffService.Api;

/// <summary>What the platform's BFF package knows this BFF by.</summary>
public static class AdminBffApplication
{
    /// <summary>
    /// The name — its keys in Redis, <c>admin-bff:session:…</c> and <c>admin-bff:data-protection:keys</c> — and the session
    /// cookie, <c>tbgp.admin.session</c>: what a deployment's Redis and its admins' browsers already hold, so they are kept.
    /// Every session must hold the platform's admin scope.
    /// </summary>
    public static readonly BffApplication Definition = new()
    {
        Name = "admin-bff",
        SessionCookieName = "tbgp.admin.session",
        RequiresAdmin = true
    };
}
