using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// The session cookie's value: a random secret only the browser holds. The server keeps its SHA-256 as the session's
/// key in Redis, so neither a log line nor a dump of Redis gives a working cookie. 256 random bits need neither a salt
/// nor a retry on collision.
/// </summary>
public static class SessionSecret
{
    private const int SizeInBytes = 32;

    /// <summary>A new secret, as the text the cookie carries.</summary>
    public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SizeInBytes));

    /// <summary>The key of the session this secret opens.</summary>
    public static string StoreKeyOf(string secret) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
