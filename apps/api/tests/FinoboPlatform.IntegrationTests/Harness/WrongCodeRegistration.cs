using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>A tenant that refuses every code, holding each refusal until the expected guesses have all arrived.</summary>
/// <param name="expected">How many guesses to wait for; one that never arrives is waited out by <paramref name="window"/>.</param>
internal sealed class WrongCodeRegistration(int expected, TimeSpan window) : IIdentityRegistration
{
    private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int _presented;

    /// <summary>How many codes reached the tenant.</summary>
    internal int Presented => Volatile.Read(ref _presented);

    /// <inheritdoc/>
    public Task<RegistrationResult> StartAsync(
        string email,
        string firstName,
        string lastName,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Only the code step is scripted.");

    /// <inheritdoc/>
    public Task<RegistrationResult> ResendCodeAsync(string continuationToken, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Only the code step is scripted.");

    // Held open so every guess is in flight at once, which is the window a read-then-charge cap loses.
    /// <inheritdoc/>
    public async Task<RegistrationResult> CompleteAsync(
        string continuationToken,
        string code,
        string password,
        CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _presented) >= expected)
        {
            _allArrived.TrySetResult();
        }

        await Task.WhenAny(_allArrived.Task, Task.Delay(window, cancellationToken));

        return new RegistrationResult(
            ContinuationToken: null,
            Session: null,
            new IdentityFailure(400, "invalid_grant"),
            CodeRefused: true);
    }
}
