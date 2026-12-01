using FinoboPlatform.ContractTests.Support.Doubles;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>What an auth host puts in place of the phone-change store and the SMS provider.</summary>
/// <param name="Flows">Stands in for the <c>phone_change</c> rows of <c>platform.auth_flow</c>.</param>
/// <param name="Sms">Records the texted code.</param>
internal sealed record AuthPhoneSeams(
    ScriptedPhoneChangeFlowRepository Flows,
    ScriptedSmsClient Sms);
