using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.StackExchangeRedis;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using StackExchange.Redis;

namespace TurnBasedGame.AdminBffService.Api.Auth;

/// <summary>
/// The Data Protection key ring — the keys that protect a sign-in's state between <c>/login</c> and <c>/signin-oidc</c> —
/// in the shared Redis, under this BFF's own application name: a sign-in started on one instance completes on another,
/// and a restart or a new container loses none of it. The keys are stored unencrypted: whoever reads that Redis holds the
/// sessions' tokens beside them anyway.
/// </summary>
public static class KeyRing
{
    /// <summary>The application name the keys are bound to: every instance of this BFF, and only they, share them.</summary>
    public const string ApplicationName = "admin-bff";

    /// <summary>The Redis list holding the keys, one XML element each.</summary>
    public const string RedisKey = "admin-bff:data-protection:keys";

    /// <summary>
    /// Keeps the key ring in Redis, on the platform's one Redis connection (<c>AddPlatformRedis</c> registers it).
    /// </summary>
    public static IServiceCollection AddKeyRingInRedis(this IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName(ApplicationName);
        services.AddOptions<KeyManagementOptions>()
            .Configure<IConnectionMultiplexer>((options, redis) =>
            {
                options.XmlRepository = new RedisXmlRepository(() => redis.GetDatabase(), RedisKey);

                // Unencrypted by choice, said here: left unset, the framework warns at every new key.
                options.XmlEncryptor = new NullXmlEncryptor();
            });

        return services;
    }
}
