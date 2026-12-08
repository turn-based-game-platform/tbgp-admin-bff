using MassTransit;
using Platform.Shared.Bff;
using TurnBasedGame.Contracts.IdentityService;

namespace TurnBasedGame.AdminBffService.Api.Sessions;

/// <summary>
/// Ends every session an account holds here once the Identity Service takes its access away — a ban, a closed account,
/// the admin's rights taken — or what it signs in with changes (a password, an e-mail address, a passkey), so its next
/// request is a 401, not only its next token refresh. Ending sessions that are already gone changes nothing, so a
/// redelivered event is harmless (this BFF has no inbox).
/// </summary>
public sealed class AccountAccessEndedConsumer(BffAccountSessions sessions)
    : IConsumer<UserBannedEvent>, IConsumer<AccountDeactivatedEvent>, IConsumer<AdminRightsRevokedEvent>,
        IConsumer<AccountCredentialsChangedEvent>
{
    public Task Consume(ConsumeContext<AccountCredentialsChangedEvent> context) =>
        sessions.EndAllAsync(context.Message.AccountId.ToString(), context.CancellationToken);

    public Task Consume(ConsumeContext<UserBannedEvent> context) =>
        sessions.EndAllAsync(context.Message.PlayerId.ToString(), context.CancellationToken);

    public Task Consume(ConsumeContext<AccountDeactivatedEvent> context) =>
        sessions.EndAllAsync(context.Message.AccountId.ToString(), context.CancellationToken);

    public Task Consume(ConsumeContext<AdminRightsRevokedEvent> context) =>
        sessions.EndAllAsync(context.Message.AccountId.ToString(), context.CancellationToken);
}
