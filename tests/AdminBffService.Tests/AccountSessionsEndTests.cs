using MassTransit.Testing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Platform.Shared.Bff;
using Platform.Shared.Testing;
using TurnBasedGame.Contracts.IdentityService;

namespace TurnBasedGame.AdminBffService.Tests;

/// <summary>
/// The Identity Service's events that take an account's access away end every session the account holds here, and no
/// other account's — the real host against the run's Redis, its bus in memory (MassTransit's test harness, which every
/// host of <see cref="AdminBff.Create"/> runs).
/// </summary>
[TestFixture]
public sealed class AccountSessionsEndTests
{
    private static WebApplicationFactory<Program> Bff => TestEnvironment.Bff;
    private static ITestHarness Harness => Bff.Services.GetRequiredService<ITestHarness>();

    [Test]
    public async Task ABan_ShouldEndEverySessionOfTheAccount_AndNoOther()
    {
        TestLog.Arrange("an account signed in on two browsers, another account on a third");
        var account = Guid.CreateVersion7();
        var first = await SeedSessionAsync(account);
        var second = await SeedSessionAsync(account);
        var stranger = await SeedSessionAsync(Guid.CreateVersion7());

        TestLog.Act("the Identity Service bans the account");
        await Harness.Bus.Publish(new UserBannedEvent
        {
            PlayerId = account,
            Reason = "x",
            BannedByAdminId = Guid.CreateVersion7()
        });

        TestLog.Assert("both of its sessions are gone, the other account's is kept");
        (await Eventually.TrueAsync(async () => await SessionOfAsync(first) is null)).Should().BeTrue();
        (await SessionOfAsync(second)).Should().BeNull();
        (await SessionOfAsync(stranger)).Should().NotBeNull();
    }

    [Test]
    public async Task AClosedAccount_ShouldEndItsSessions()
    {
        TestLog.Arrange("an account signed in on two browsers, another account on a third");
        var account = Guid.CreateVersion7();
        var first = await SeedSessionAsync(account);
        var second = await SeedSessionAsync(account);
        var stranger = await SeedSessionAsync(Guid.CreateVersion7());

        TestLog.Act("the Identity Service closes the account");
        await Harness.Bus.Publish(new AccountDeactivatedEvent { AccountId = account });

        TestLog.Assert("both of its sessions are gone, the other account's is kept");
        (await Eventually.TrueAsync(async () => await SessionOfAsync(first) is null)).Should().BeTrue();
        (await SessionOfAsync(second)).Should().BeNull();
        (await SessionOfAsync(stranger)).Should().NotBeNull();
    }

    [Test]
    public async Task TakenAdminRights_ShouldEndTheAdminsSessions()
    {
        TestLog.Arrange("an admin signed in on two browsers, another admin on a third");
        var account = Guid.CreateVersion7();
        var first = await SeedSessionAsync(account);
        var second = await SeedSessionAsync(account);
        var stranger = await SeedSessionAsync(Guid.CreateVersion7());

        TestLog.Act("the Identity Service takes the admin's rights");
        await Harness.Bus.Publish(new AdminRightsRevokedEvent { AccountId = account });

        TestLog.Assert("both of its sessions are gone, the other admin's is kept");
        (await Eventually.TrueAsync(async () => await SessionOfAsync(first) is null)).Should().BeTrue();
        (await SessionOfAsync(second)).Should().BeNull();
        (await SessionOfAsync(stranger)).Should().NotBeNull();
    }

    [Test]
    public async Task ChangedSignInCredentials_ShouldEndEverySessionOfTheAccount_AndNoOther()
    {
        TestLog.Arrange("an admin signed in on two browsers, another admin on a third");
        var account = Guid.CreateVersion7();
        var first = await SeedSessionAsync(account);
        var second = await SeedSessionAsync(account);
        var stranger = await SeedSessionAsync(Guid.CreateVersion7());

        TestLog.Act("the admin's password changes at the Identity Service");
        await Harness.Bus.Publish(new AccountCredentialsChangedEvent { AccountId = account });

        TestLog.Assert("both of its sessions are gone, the other admin's is kept");
        (await Eventually.TrueAsync(async () => await SessionOfAsync(first) is null)).Should().BeTrue();
        (await SessionOfAsync(second)).Should().BeNull();
        (await SessionOfAsync(stranger)).Should().NotBeNull();
    }

    /// <summary>An admin session of <paramref name="account"/>, stored as the sign-in flow would; the secret its cookie would hold.</summary>
    private static async Task<string> SeedSessionAsync(Guid account)
    {
        var secret = SessionSecret.Create();
        var now = Bff.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        using var scope = Bff.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISessionStore>().SaveAsync(new BffSession
        {
            SessionId = Guid.CreateVersion7().ToString("N"),
            StoreKey = SessionSecret.StoreKeyOf(secret),
            AccessToken = AdminBff.AdminAccessToken,
            RefreshToken = AdminBff.SessionRefreshToken,
            AccessTokenExpiresAtUtc = now.AddHours(1),
            UserId = account.ToString(),
            SignedInAtUtc = now
        });
        return secret;
    }

    private static async Task<BffSession?> SessionOfAsync(string secret)
    {
        using var scope = Bff.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISessionStore>().GetAsync(SessionSecret.StoreKeyOf(secret));
    }
}
