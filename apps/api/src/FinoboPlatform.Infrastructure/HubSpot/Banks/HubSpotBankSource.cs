using FinoboPlatform.Core;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

namespace FinoboPlatform.Infrastructure.HubSpot.Banks;

/// <summary>The banks offered: the visible options of the contact property a customer's current bank is written to.</summary>
public sealed class HubSpotBankSource(HubSpotTransport transport) : IBankSource
{
    /// <summary>The contact property whose visible options are the banks offered.</summary>
    public const string PropertyName = "beregner_voksen_1_nuvaerende_bank";

    internal const string PropertyPath = $"crm/properties/2026-03/contacts/{PropertyName}";

    private const string Operation = "properties.get";

    /// <inheritdoc/>
    /// <exception cref="HubSpotException">The read failed, or its answer does not bind.</exception>
    public async Task<IReadOnlyList<BankOption>> ListAsync(CancellationToken cancellationToken)
    {
        var property = await transport.SendAsync<BankProperty>(
            new HubSpotRequest(Operation, HttpMethod.Get, PropertyPath) { Timeout = Timeouts.HubSpotBankListRead },
            cancellationToken);

        return [.. property.Options.Where(option => !option.Hidden).Select(option => new BankOption(option.Label, option.Value))];
    }
}
