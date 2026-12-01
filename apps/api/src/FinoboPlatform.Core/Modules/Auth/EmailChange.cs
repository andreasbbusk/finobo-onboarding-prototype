using System.Globalization;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Changes an account's email in three steps, proving the current address before the new one. See <c>docs/api/shared/email.md</c>.</summary>
public sealed partial class EmailChange(
    IEmailChangeFlowRepository flows,
    IEmailClient email,
    IPersonContactLookup people,
    IPersonContactMirror contacts,
    IIdentityAdministration accounts,
    PlusAddressPolicy plusAddresses,
    TimeProvider clock,
    ILogger<EmailChange> logger)
{
    private static readonly string ValidForMinutes =
        ContactChangePolicy.CodeTtlMinutes.ToString(CultureInfo.InvariantCulture);

    /// <summary>Mails a one-time code to the address the account holds and opens the flow that moves it to <paramref name="address"/>.</summary>
    /// <returns>The flow id both confirm steps present with their codes.</returns>
    /// <exception cref="NotFoundException">The account has no person row, or the row has no address to prove.</exception>
    /// <exception cref="BadRequestException">The address is a refused plus address, or the one the account already holds.</exception>
    /// <exception cref="BadGatewayException">The provider would not take the message.</exception>
    public async Task<Guid> StartAsync(Guid accountId, string address, CancellationToken cancellationToken)
    {
        plusAddresses.ThrowIfRefused(address);

        var currentAddress = (await people.FindContactAsync(accountId, cancellationToken))?.Email
            ?? throw NoPerson();

        // Case-insensitive, or a case-only change would mail a code for a no-op.
        if (string.Equals(currentAddress, address, StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException(AuthModuleMessages.EmailUnchanged);
        }

        // Drawn here, not by the column default, because it salts the digest written with the row.
        var (pendingChange, code) = PendingContactChange.WithNewCode(Guid.NewGuid(), address, clock.GetUtcNow());

        // Before the send, so a refused send leaves an expiring flow, not an unredeemable code.
        if (!await flows.StartAsync(accountId, pendingChange, cancellationToken))
        {
            throw NoPerson();
        }

        await SendAsync(CurrentAddressMail(pendingChange, currentAddress, code), cancellationToken);

        return pendingChange.Id;
    }

    /// <summary>Redeems the code mailed to the current address, then mails a code to the new one.</summary>
    /// <exception cref="BadRequestException">Unknown, expired, spent or already advanced flow, or a wrong code.</exception>
    /// <exception cref="BadGatewayException">The provider would not take the message.</exception>
    public async Task ConfirmCurrentAsync(
        Guid accountId,
        Guid flowId,
        string code,
        CancellationToken cancellationToken)
    {
        var pendingChange = await RedeemAsync(accountId, flowId, EmailChangeStage.CurrentAddress, code, cancellationToken);
        var (newAddressChange, newCode) =
            PendingContactChange.WithNewCode(pendingChange.Id, pendingChange.NewValue, clock.GetUtcNow());

        // Before the send, and conditional, so two correct codes in flight mail one new code, not two.
        if (!await flows.AdvanceAsync(newAddressChange, cancellationToken))
        {
            throw Refused();
        }

        await SendAsync(NewAddressMail(newAddressChange, newCode), cancellationToken);
    }

    /// <summary>Redeems the code mailed to the new address and moves the account onto it.</summary>
    /// <exception cref="BadRequestException">Unknown, expired or spent flow, one that has not proved the current address, or a wrong code.</exception>
    /// <exception cref="ConflictException">The directory would not take the address.</exception>
    /// <exception cref="NotFoundException">The person row went away mid-change.</exception>
    public async Task ConfirmAsync(
        Guid accountId,
        Guid flowId,
        string code,
        CancellationToken cancellationToken)
    {
        var pendingChange = await RedeemAsync(accountId, flowId, EmailChangeStage.NewAddress, code, cancellationToken);

        await WriteIdentityAsync(accountId, pendingChange.NewValue, cancellationToken);

        if (!await contacts.MirrorEmailAsync(accountId, pendingChange.NewValue, cancellationToken))
        {
            throw NoPerson();
        }

        await flows.ConsumeAsync(pendingChange.Id, cancellationToken);
    }

    /// <exception cref="BadRequestException">No such flow at <paramref name="stage"/>, or a wrong code.</exception>
    private async Task<PendingContactChange> RedeemAsync(
        Guid accountId,
        Guid flowId,
        EmailChangeStage stage,
        string code,
        CancellationToken cancellationToken) =>
        await ContactChangeRedemption.RedeemAsync(
            () => flows.ChargeAsync(
                accountId,
                flowId,
                stage,
                clock.GetUtcNow(),
                ContactChangePolicy.MaxAttempts,
                cancellationToken),
            (chargedFlowId, token) => flows.RefundAsync(chargedFlowId, stage, token),
            code,
            logger)
        ?? throw Refused();

    /// <exception cref="ConflictException">The directory refused the address.</exception>
    private async Task WriteIdentityAsync(Guid accountId, string address, CancellationToken cancellationToken)
    {
        var result = await accounts.SetEmailAsync(accountId, address, cancellationToken);

        if (result.Failure is { } failure)
        {
            IdentityFailureClassifier.ThrowUnlessClientError(logger, failure, IdentityOperation.SetEmail);

            // Every client-side refusal answers as "address taken"; the log shows the real cause.
            LogIdentityRefused(failure.Status, failure.Code);

            throw new ConflictException(AuthModuleMessages.EmailInUse);
        }
    }

    /// <exception cref="BadGatewayException">The provider would not take the message.</exception>
    private async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var delivery = await email.SendAsync(message, cancellationToken);
        if (!delivery.Delivered)
        {
            throw new BadGatewayException(AuthModuleMessages.EmailChangeSendFailed);
        }
    }

    // Masked, as the current mailbox may no longer be the customer's own.
    private static EmailMessage CurrentAddressMail(PendingContactChange pendingChange, string currentAddress, string code) =>
        Mailed("email-change-current-code", currentAddress, $"email-change-current/{pendingChange.Id}", new Dictionary<string, string>
        {
            ["code"] = code,
            ["validForMinutes"] = ValidForMinutes,
            ["maskedNewAddress"] = Email.MaskedEmail.Of(pendingChange.NewValue),
        });

    private static EmailMessage NewAddressMail(PendingContactChange pendingChange, string code) =>
        Mailed("email-change-code", pendingChange.NewValue, $"email-change/{pendingChange.Id}", new Dictionary<string, string>
        {
            ["code"] = code,
            ["validForMinutes"] = ValidForMinutes,
        });

    private static EmailMessage Mailed(
        string template,
        string address,
        string idempotencyKey,
        IReadOnlyDictionary<string, string> values)
    {
        var mail = EmailTemplate.Load(template).Render(values);

        return new EmailMessage(EmailKind.Account, address, mail.Subject, mail.Html, idempotencyKey);
    }

    private static BadRequestException Refused() =>
        new(AuthModuleMessages.InvalidContactChangeCode);

    private static NotFoundException NoPerson() =>
        new(AuthModuleMessages.NoPersonToChangeEmailFor);

    // Not "Code": the Sentry scrubber drops an exact `code` key, the spelling OTP codes use.
    [LoggerMessage(
        EventId = 43,
        Level = LogLevel.Warning,
        Message = "The directory refused an email change {ProviderStatus} {ProviderErrorCode}")]
    private partial void LogIdentityRefused(int? providerStatus, string? providerErrorCode);
}
