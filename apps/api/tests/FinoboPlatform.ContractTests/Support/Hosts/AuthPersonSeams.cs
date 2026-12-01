using FinoboPlatform.ContractTests.Support.Doubles;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>What an auth host puts in place of <c>platform.person</c>.</summary>
/// <param name="Provisioner">What the account-to-person link was asked to do.</param>
/// <param name="Mirror">What the contact details were mirrored as.</param>
/// <param name="Contact">The address source for <c>GET /auth/me</c> and the password change.</param>
/// <param name="Floor">Stands in for the revocation floor column.</param>
/// <param name="Accounts">What the password reset asked which account an address belongs to.</param>
/// <param name="Invitees">Who a live invite token names, for the signup from an invite link.</param>
internal sealed record AuthPersonSeams(
    ScriptedPersonProvisioner Provisioner,
    RecordingPersonContactMirror Mirror,
    ScriptedPersonContactLookup Contact,
    ScriptedRevocationFloor Floor,
    ScriptedPersonAccountLookup Accounts,
    ScriptedInviteeRepository Invitees);
