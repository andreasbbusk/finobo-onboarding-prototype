using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Stands in for the privileged onboarding writes and their closing stamp, recording their order.</summary>
internal sealed class ScriptedOnboardingRepository : IOnboardingRepository
{
    /// <summary>The property id the session write answers with.</summary>
    internal static readonly Guid PropertyId = Guid.Parse("3f0b8c22-6d51-4a7e-9b18-2c5d4e6f8a10");

    private readonly List<string> _calls = [];

    /// <summary>Every call it received, named by the port method, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>Whether the contact write found a person row — false is its <c>P0002</c>.</summary>
    internal bool ContactWritten { get; set; } = true;

    /// <summary>Whether the completion stamp found a person row.</summary>
    internal bool RegistrationCompleted { get; set; } = true;

    /// <summary>The call name that throws <see cref="Failure"/> instead of answering, or null.</summary>
    internal string? FailsAt { get; set; }

    /// <summary>What <see cref="FailsAt"/> throws.</summary>
    internal Exception Failure { get; set; } =
        new Core.Errors.InternalErrorException(OnboardingMessages.CaseWriteFailed);

    /// <summary>The goals the goal write was given.</summary>
    internal IReadOnlyList<OnboardingGoal>? Goals { get; private set; }

    /// <summary>The contact the contact write was given.</summary>
    internal OnboardingContact? Contact { get; private set; }

    /// <summary>The consent provenance the contact write was given.</summary>
    internal string? ConsentSource { get; private set; }

    /// <summary>The row <see cref="FindByEmailAsync"/> answers with; null is a free address.</summary>
    internal ExistingPerson? EmailHolder { get; set; }

    /// <summary>Every abandoned person <see cref="DeleteAbandonedAsync"/> was asked to remove.</summary>
    internal List<Guid> Deleted { get; } = [];

    /// <summary>The row <see cref="FindAsync"/> answers with at confirm.</summary>
    internal ExistingPerson? Person { get; set; }

    // The lookups are not recorded: Calls is the write order.

    /// <inheritdoc/>
    public Task<ExistingPerson?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(EmailHolder);

    /// <inheritdoc/>
    public Task<ExistingPerson?> FindAsync(Guid personId, CancellationToken cancellationToken) =>
        Task.FromResult(Person);

    /// <inheritdoc/>
    public Task DeleteAbandonedAsync(Guid personId, string verifiedPhone, CancellationToken cancellationToken)
    {
        Deleted.Add(personId);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<int> DeleteUnclaimedCasesAsync(DateTimeOffset claimExpiredBefore, CancellationToken cancellationToken) =>
        Task.FromResult(0);

    /// <inheritdoc/>
    public Task<Guid> StartSessionAsync(
        Guid personId,
        EnrichedProperty enriched,
        CancellationToken cancellationToken) =>
        Answer(nameof(StartSessionAsync), PropertyId);

    /// <inheritdoc/>
    public Task SaveGoalsAsync(
        Guid personId,
        IReadOnlyList<OnboardingGoal> goals,
        CancellationToken cancellationToken)
    {
        Goals = goals;

        return Answer(nameof(SaveGoalsAsync), true);
    }

    /// <inheritdoc/>
    public Task SaveLoansAsync(
        Guid personId,
        Guid propertyId,
        IReadOnlyList<OnboardingLoan> loans,
        CancellationToken cancellationToken) =>
        Answer(nameof(SaveLoansAsync), true);

    /// <inheritdoc/>
    public Task<bool> SaveContactAsync(
        Guid personId,
        OnboardingContact contact,
        string source,
        CancellationToken cancellationToken)
    {
        Contact = contact;
        ConsentSource = source;

        return Answer(nameof(SaveContactAsync), ContactWritten);
    }

    /// <inheritdoc/>
    public Task<bool> CompleteRegistrationAsync(Guid personId, CancellationToken cancellationToken) =>
        Answer(nameof(CompleteRegistrationAsync), RegistrationCompleted);

    private Task<T> Answer<T>(string call, T value)
    {
        _calls.Add(call);

        return string.Equals(FailsAt, call, StringComparison.Ordinal)
            ? Task.FromException<T>(Failure)
            : Task.FromResult(value);
    }
}
