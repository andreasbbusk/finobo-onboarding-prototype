using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Doubles;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>What an auth host puts in place of the three flow stores and the email client.</summary>
/// <param name="Flows">Stands in for the <c>email_change_current</c> and <c>email_change</c> rows of <c>platform.auth_flow</c>.</param>
/// <param name="Mail">Records the mailed code.</param>
/// <param name="Registrations">Stands in for the <c>sign_up</c> rows of the same table.</param>
/// <param name="Resets">Stands in for the <c>password_reset</c> rows of the same table.</param>
internal sealed record AuthEmailSeams(
    ScriptedEmailChangeFlowRepository Flows,
    ScriptedEmailClient Mail,
    ScriptedSignUpFlowRepository Registrations,
    ScriptedPasswordResetFlowRepository Resets);
