using Platform.Shared.Bff;

namespace TurnBasedGame.AdminBffService.Api;

/// <summary>What the platform's BFF package knows this BFF by.</summary>
public static class AdminBffApplication
{
    /// <summary>
    /// The name — the prefix of its keys in Redis: the sessions <c>admin-bff:sessions:…</c> with an index per account
    /// <c>admin-bff:account:{id}:sessions</c>, and the key ring <c>admin-bff:data-protection:keys</c> — and the session
    /// cookie, <c>tbgp.admin.session</c>: the name and the cookie are what a deployment's Redis and its admins' browsers
    /// already hold, so they are kept.
    /// Every session must hold the platform's admin scope, and every sign-in is the admin's own step, made there and then:
    /// the Identity Service is asked for a sign-in made anew, and one it held from before is refused
    /// (<c>/?signInError=Bff.SignInFailed</c>) — an admin's power is not opened by a sign-in left in a browser.
    /// </summary>
    public static readonly BffApplication Definition = new()
    {
        Name = "admin-bff",
        SessionCookieName = "tbgp.admin.session",
        RequiresAdmin = true,
        SignsInAnewEachTime = true
    };
}
