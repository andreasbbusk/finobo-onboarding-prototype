using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Core.Modules.Onboarding;

/// <summary>Writes a pre-account case onto a person. See <c>docs/api/modules/onboarding.md</c>.</summary>
public sealed class OnboardingCaseService(
    IPersonProvisioner people,
    IOnboardingRepository onboardingRepository,
    IHouseholdService household,
    ICalculatorRunner calculators)
{
    /// <summary>
    /// Stores a calculated case on a new person with no login and no contact, in a household of the given size,
    /// claimable until <paramref name="claimExpiresAt"/>.
    /// </summary>
    /// <param name="adults">The household's adults, the caller included.</param>
    /// <param name="calculation">The calculation made over the case, stored as it is rather than made again.</param>
    /// <param name="claimExpiresAt">The expiry of the phone proof the calculation step was called with.</param>
    /// <exception cref="InternalErrorException">The person, one of the case's writes or the household was refused.</exception>
    public async Task<StoredCase> StoreAsync(
        OnboardingCase submittedCase,
        int adults,
        int children,
        HouseholdEconomy economy,
        RefinancingOutcome.Calculated calculation,
        DateTimeOffset claimExpiresAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(submittedCase);

        // No compensation, as for create-account: a refused write leaves the person this request wrote (D143).
        var personId = await people.CreateAsync(Anonymous(claimExpiresAt), cancellationToken);

        await WriteAsync(personId, submittedCase, cancellationToken);
        await household.CreateHouseholdAsync(personId, adults, children, economy, cancellationToken);
        var run = await calculators.StoreForPersonAsync(personId, submittedCase.Loans, calculation, cancellationToken);

        return new StoredCase(personId, run);
    }

    /// <summary>The property, the goals and the loans, in order. A failure in any of them is fatal.</summary>
    /// <returns>The property id.</returns>
    /// <exception cref="InternalErrorException">One of the writes was refused.</exception>
    public async Task<Guid> WriteAsync(Guid personId, OnboardingCase submittedCase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(submittedCase);

        var propertyId = await onboardingRepository
            .StartSessionAsync(personId, submittedCase.Property, cancellationToken);

        // Skipped rather than called with an empty set: the function raises 22023 on an
        // empty array, so that a replace can never wipe a goal set to zero.
        if (submittedCase.Goals.Count > 0)
        {
            await onboardingRepository.SaveGoalsAsync(personId, submittedCase.Goals, cancellationToken);
        }

        await onboardingRepository.SaveLoansAsync(personId, propertyId, submittedCase.Loans, cancellationToken);

        return propertyId;
    }

    /// <summary>The person a pre-account case is stored on: personal data waits for create-account.</summary>
    private static UnclaimedPerson Anonymous(DateTimeOffset claimExpiresAt) =>
        new(new PersonContact(Email: null, Phone: null), ClaimExpiresAt: claimExpiresAt);
}
