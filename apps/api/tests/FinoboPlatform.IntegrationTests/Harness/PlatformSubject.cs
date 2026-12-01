namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// One seeded test subject: its <see cref="PlatformPerson"/> and the id of the single
/// row it owns in every <c>platform</c> table a per-person policy filters, so an
/// isolation test can say "A sees this id and none of B's". Named properties rather
/// than a positional record because every member is a <see cref="Guid"/>: positionally,
/// two transposed arguments compile and leave the assertion comparing the wrong id
/// against the wrong table.
/// </summary>
internal sealed record PlatformSubject
{
    /// <summary>The account id and the person row provisioned for it.</summary>
    internal required PlatformPerson Person { get; init; }

    /// <summary>Subject of <c>consent_event: select own</c>.</summary>
    internal required Guid ConsentEventId { get; init; }

    /// <summary>Subject of the two <c>property</c> policies.</summary>
    internal required Guid PropertyId { get; init; }

    /// <summary>Subject of the two <c>property_value</c> policies.</summary>
    internal required Guid PropertyValueId { get; init; }

    /// <summary>
    /// The <c>realkredit</c> loan, and therefore the key of the subject's <c>mortgage_loan</c>
    /// row: subject of <c>mortgage_loan: select own</c> and <c>update own</c>.
    /// </summary>
    internal required Guid MortgageLoanId { get; init; }

    /// <summary>
    /// The <c>banklaan</c> loan, which deliberately has no <c>mortgage_loan</c> row —
    /// <c>save_onboarding_loans</c> writes mortgage detail for <c>realkredit</c> only — and is
    /// therefore the one free target for <c>mortgage_loan: insert own</c>.
    /// </summary>
    internal required Guid BankLoanId { get; init; }

    /// <summary>Subject of <c>goal: select own</c>.</summary>
    internal required Guid GoalId { get; init; }

    /// <summary>
    /// Subject of <c>calculator_run: select own</c> and <c>calculator_result_refinancing: select own</c>; the
    /// audit row and the figures row use the same id.
    /// </summary>
    internal required Guid CalculatorAuditId { get; init; }

    /// <summary>Subject of <c>household: select household</c>.</summary>
    internal required Guid HouseholdId { get; init; }

    /// <summary>
    /// Another person in the same household. Subject of <c>person: select household</c>.
    /// Must not be the caller: that row is already visible under <c>person: select own</c>,
    /// whether or not this member later has a login of their own.
    /// </summary>
    internal required Guid HouseholdMemberPersonId { get; init; }

    /// <summary>
    /// A live invite on the subject's own household, inviting <see cref="HouseholdMemberPersonId"/>.
    /// Subject of <c>household_invite: select household</c>.
    /// </summary>
    internal required Guid InviteId { get; init; }

    /// <summary>What <c>auth.uid()</c> has to return for a policy to match.</summary>
    internal Guid AuthUserId => Person.AuthUserId;

    /// <summary>Subject of the two <c>person</c> policies, and the key every domain row hangs off.</summary>
    internal Guid PersonId => Person.PersonId;

    /// <summary>Both loans: what the two <c>loan</c> policies and <c>loan_person: select own</c> filter.</summary>
    internal IReadOnlyList<Guid> LoanIds => [MortgageLoanId, BankLoanId];
}
