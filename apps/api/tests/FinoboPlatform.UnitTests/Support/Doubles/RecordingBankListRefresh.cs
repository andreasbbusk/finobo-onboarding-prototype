using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A bank list refresh that only counts the refreshes asked for, each of which fails.</summary>
internal sealed class RecordingBankListRefresh : IBankListRefresh
{
    /// <summary>How many refreshes were asked for.</summary>
    internal int Calls { get; private set; }

    /// <inheritdoc/>
    public Task<bool> RefreshAsync()
    {
        Calls++;

        return Task.FromResult(false);
    }
}
