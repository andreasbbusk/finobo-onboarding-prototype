using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Core.Sms;
using FinoboPlatform.Core.Sms.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Changes an account's phone number once a code texted to the new number comes back.</summary>
public sealed class PhoneChange(
    IPhoneChangeFlowRepository flows,
    ISmsClient sms,
    IPersonContactLookup people,
    TimeProvider clock,
    ILogger<PhoneChange> logger)
{
    /// <summary>Texts a one-time code to <paramref name="phone"/> and opens the flow that moves the account onto it.</summary>
    /// <param name="phone">Canonical E.164, as the request DTO validated it.</param>
    /// <returns>The flow id the confirm step presents with the code.</returns>
    /// <exception cref="NotFoundException">The account has no person row.</exception>
    /// <exception cref="BadRequestException">The number is the confirmed one the account already holds.</exception>
    /// <exception cref="BadGatewayException">The provider would not take the message.</exception>
    public async Task<Guid> StartAsync(Guid accountId, string phone, CancellationToken cancellationToken)
    {
        var contact = await people.FindContactAsync(accountId, cancellationToken) ?? throw NoPerson();

        // An unconfirmed number on file can still be proved here.
        if (contact.PhoneConfirmed && string.Equals(contact.Phone, phone, StringComparison.Ordinal))
        {
            throw new BadRequestException(AuthModuleMessages.PhoneUnchanged);
        }

        var (pendingChange, code) = PendingContactChange.WithNewCode(Guid.NewGuid(), phone, clock.GetUtcNow());

        // Opened before the send, so a refused send leaves a flow that expires on its own.
        if (!await flows.StartAsync(accountId, pendingChange, cancellationToken))
        {
            throw NoPerson();
        }

        var delivery = await sms.SendAsync(new SmsMessage(phone, AuthModuleMessages.PhoneChangeCode(code)), cancellationToken);
        if (!delivery.Delivered)
        {
            throw new BadGatewayException(AuthModuleMessages.PhoneChangeSendFailed);
        }

        return pendingChange.Id;
    }

    /// <summary>Redeems the texted code and moves the account onto the new number, confirmed.</summary>
    /// <exception cref="BadRequestException">Unknown, expired or spent flow, another account's, or a wrong code.</exception>
    /// <exception cref="NotFoundException">The person row went away mid-change.</exception>
    public async Task ConfirmAsync(Guid accountId, Guid flowId, string code, CancellationToken cancellationToken)
    {
        var pendingChange = await ContactChangeRedemption.RedeemAsync(
                () => flows.ChargeAsync(accountId, flowId, clock.GetUtcNow(), ContactChangePolicy.MaxAttempts, cancellationToken),
                (chargedFlowId, token) => flows.RefundAsync(chargedFlowId, token),
                code,
                logger)
            ?? throw Refused();

        var confirmation = await flows.ConfirmAsync(accountId, pendingChange, cancellationToken);
        if (confirmation == PhoneChangeConfirmation.FlowGone)
        {
            throw Refused();
        }

        if (confirmation == PhoneChangeConfirmation.NoPerson)
        {
            throw NoPerson();
        }
    }

    private static BadRequestException Refused() =>
        new(AuthModuleMessages.InvalidContactChangeCode);

    private static NotFoundException NoPerson() =>
        new(AuthModuleMessages.NoPersonToChangePhoneFor);
}
