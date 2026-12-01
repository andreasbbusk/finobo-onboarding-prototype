using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for the onboarding write functions, so no privileged write is refused here;
/// <c>OnboardingCreateAccountTests</c> runs them against a real database.
/// </summary>
internal sealed class ScriptedOnboardingRepository : IOnboardingRepository
{
    private readonly List<OnboardingWrite> _calls = [];

    /// <summary>Every call it received, in order.</summary>
    internal IReadOnlyList<OnboardingWrite> Calls => _calls;

    /// <summary>The property id the session write answers with.</summary>
    internal Guid PropertyId { get; set; } = OnboardingApiHost.PropertyId;

    /// <summary>Whether the contact write found a person row — false is its <c>P0002</c>.</summary>
    internal bool ContactWritten { get; set; } = true;

    /// <summary>Whether the completion stamp found a person row.</summary>
    internal bool RegistrationCompleted { get; set; } = true;

    /// <summary>The step that throws <see cref="Failure"/> instead of answering.</summary>
    internal OnboardingWrite? FailsAt { get; set; }

    /// <summary>
    /// What <see cref="FailsAt"/> throws, defaulting to what
    /// <c>OnboardingRepository</c> raises for a refused case write.
    /// </summary>
    internal Exception Failure { get; set; } =
        new Core.Errors.InternalErrorException(OnboardingMessages.CaseWriteFailed);

    /// <summary>Awaited, without the caller's token, before the unclaimed case delete answers, so a test can end it after a stop.</summary>
    internal Task UnclaimedCasesGate { get; set; } = Task.CompletedTask;

    /// <summary>The property the session write was given.</summary>
    internal EnrichedProperty? Property { get; private set; }

    /// <summary>The goals the goal write was given.</summary>
    internal IReadOnlyList<OnboardingGoal>? Goals { get; private set; }

    /// <summary>The loans the loan write was given.</summary>
    internal IReadOnlyList<OnboardingLoan>? Loans { get; private set; }

    /// <summary>The contact the contact write was given.</summary>
    internal OnboardingContact? Contact { get; private set; }

    /// <summary>The consent provenance the contact write was given.</summary>
    internal string? ConsentSource { get; private set; }

    /// <summary>The row the address lookup answers with; null is a free address.</summary>
    internal ExistingPerson? EmailHolder { get; set; }

    public Task<ExistingPerson?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(EmailHolder);

    public Task<ExistingPerson?> FindAsync(Guid personId, CancellationToken cancellationToken) =>
        Task.FromResult<ExistingPerson?>(null);

    public Task DeleteAbandonedAsync(Guid personId, string verifiedPhone, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public async Task<int> DeleteUnclaimedCasesAsync(DateTimeOffset claimExpiredBefore, CancellationToken cancellationToken)
    {
        var answer = Answer(OnboardingWrite.UnclaimedCases, 0);
        await UnclaimedCasesGate;

        return await answer;
    }

    public Task<Guid> StartSessionAsync(
        Guid personId,
        EnrichedProperty enriched,
        CancellationToken cancellationToken)
    {
        Property = enriched;

        return Answer(OnboardingWrite.Property, PropertyId);
    }

    public Task SaveGoalsAsync(
        Guid personId,
        IReadOnlyList<OnboardingGoal> goals,
        CancellationToken cancellationToken)
    {
        Goals = goals;

        return Answer(OnboardingWrite.Goals, true);
    }

    public Task SaveLoansAsync(
        Guid personId,
        Guid propertyId,
        IReadOnlyList<OnboardingLoan> loans,
        CancellationToken cancellationToken)
    {
        Loans = loans;

        return Answer(OnboardingWrite.Loans, true);
    }

    public Task<bool> SaveContactAsync(
        Guid personId,
        OnboardingContact contact,
        string source,
        CancellationToken cancellationToken)
    {
        Contact = contact;
        ConsentSource = source;

        return Answer(OnboardingWrite.Contact, ContactWritten);
    }

    public Task<bool> CompleteRegistrationAsync(Guid personId, CancellationToken cancellationToken) =>
        Answer(OnboardingWrite.Completion, RegistrationCompleted);

    private Task<T> Answer<T>(OnboardingWrite write, T value)
    {
        _calls.Add(write);

        return FailsAt == write ? Task.FromException<T>(Failure) : Task.FromResult(value);
    }
}
