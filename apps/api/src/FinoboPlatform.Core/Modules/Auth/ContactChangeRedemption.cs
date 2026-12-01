using FinoboPlatform.Core.Security;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>The charge, compare and refund every contact-change confirm step runs before it acts on the code.</summary>
internal static class ContactChangeRedemption
{
    /// <summary>Charges one attempt, compares <paramref name="code"/>, and gives the attempt back once the code matches.</summary>
    /// <param name="charge">Charges the caller's flow and reads it back as charged.</param>
    /// <param name="refund">Gives one attempt back to the flow with the given id.</param>
    /// <returns>The charged change; <see langword="null"/> where no flow could be charged or the code is wrong.</returns>
    internal static async Task<PendingContactChange?> RedeemAsync(
        Func<Task<PendingContactChange?>> charge,
        Func<Guid, CancellationToken, Task> refund,
        string code,
        ILogger logger)
    {
        // Charged before the comparison, so the cap holds for guesses in flight together.
        if (await charge() is not { } pendingChange
            || !SecretComparer.Matches(ContactChangeCode.Hash(pendingChange.Id, code), pendingChange.SecretHash))
        {
            return null;
        }

        // Only a wrong code keeps its charge, so nothing that fails past this point costs one.
        await AttemptRefund.RefundAsync(token => refund(pendingChange.Id, token), logger);

        return pendingChange;
    }
}
