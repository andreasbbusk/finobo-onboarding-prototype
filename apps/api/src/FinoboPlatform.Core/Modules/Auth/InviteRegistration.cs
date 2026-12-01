using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Invites.Interfaces;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Signup from an invite link, on the invited person.</summary>
public sealed class InviteRegistration(IInviteeRepository inviteeRepository, Registration registrations, PlusAddressPolicy plusAddresses)
{
    /// <summary>Mails the code to the person the live invite names; the last name is saved with the flow.</summary>
    /// <exception cref="BadRequestException">No live invite, an existing login, a person missing an address or a first name, or an address the plus-address policy refuses.</exception>
    public async Task<InviteSignUp> SignUpAsync(string rawToken, string lastName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rawToken);

        var invitee = await inviteeRepository.FindLiveInviteeAsync(rawToken, cancellationToken);
        var invited = InviteeToSignUp(invitee);

        if (invited is null)
        {
            throw Refused();
        }

        var (personId, email, firstName) = invited.Value;
        plusAddresses.ThrowIfRefused(email);
        var flowId = await registrations.StartForInviteeAsync(
            personId,
            new RegistrationContact(email, firstName, lastName),
            cancellationToken);

        return new InviteSignUp(flowId, MaskedEmail.Of(email));
    }

    /// <summary>Person id, email and first name, or null when there is no live invite or the person cannot register.</summary>
    private static (Guid PersonId, string Email, string FirstName)? InviteeToSignUp(Invitee? invitee)
    {
        if (invitee is null || invitee.HasLogin)
        {
            return null;
        }

        if (string.IsNullOrEmpty(invitee.Email) || string.IsNullOrEmpty(invitee.FirstName))
        {
            return null;
        }

        return (invitee.PersonId, invitee.Email, invitee.FirstName);
    }

    // One refusal for a dead token, an existing login, and a missing address or first name.
    private static BadRequestException Refused() => new(AuthModuleMessages.InviteSignUpRefused);
}
