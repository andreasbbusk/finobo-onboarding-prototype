using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Loans.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Loans;

/// <summary>
/// Reads the caller's own loans, in the caller's own scope.
/// See <c>docs/api/modules/loans.md</c>.
/// </summary>
internal sealed partial class LoanRepository(
    PlatformScopeFactory scopes,
    IPersonDirectory people,
    ILogger<LoanRepository> logger) : ILoanRepository
{
    /// <summary>The caller's live loans, oldest first.</summary>
    /// <returns>Empty where they hold none and where they have no person row.</returns>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    public Task<IReadOnlyList<Loan>> ListForCallerAsync(Guid authUserId, CancellationToken cancellationToken) =>
        scopes.RunAsUserAsync(
            authUserId,
            database => ReadAsync(database, authUserId, cancellationToken),
            LogReadFailed,
            LoanMessages.ReadFailed,
            cancellationToken);

    private async Task<IReadOnlyList<Loan>> ReadAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken)
    {
        var personId = await people.FindPersonIdAsync(authUserId, cancellationToken);

        return personId is null
            ? []
            : await LoansOfAsync(database, personId.Value, cancellationToken);
    }

    // The ! on MortgageLoan asserts nothing: EF translates the optional join to a LEFT JOIN, so a loan
    // with no mortgage_loan row reads as nulls. A null check instead would change the SQL.
    /// <summary>The person's live loans with their mortgage detail, oldest first.</summary>
    private static async Task<IReadOnlyList<Loan>> LoansOfAsync(
        PlatformDbContext database,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var rows = await database.Loans
            .AsNoTracking()
            .Where(loan => loan.DeletedAt == null && loan.People.Any(person => person.Id == personId))
            .OrderBy(loan => loan.CreatedAt)
            .ThenBy(loan => loan.Id)
            .Select(loan => new StoredLoan
            {
                Id = loan.Id,
                PropertyId = loan.PropertyId,
                Category = loan.Category,
                RateType = loan.RateType,
                InterestRate = loan.InterestRate,
                RemainingTermYears = loan.RemainingTermYears,
                RemainingDebt = loan.RemainingDebt,
                Repayment = loan.Repayment,
                Note = loan.Note,
                VariableSubtype = loan.MortgageLoan!.VariableSubtype,
                OtherVariableRateType = loan.MortgageLoan!.OtherVariableRateType,
                RefinancingDate = loan.MortgageLoan!.RefinancingDate,
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(ToLoan)];
    }

    // No cast on the amounts: decimal is what numeric(12,2) and numeric(10,4) are, and
    // converting here would round for every consumer, including ones that never serialize.
    private static Loan ToLoan(StoredLoan stored) =>
        new()
        {
            Id = stored.Id,
            PropertyId = stored.PropertyId,
            Category = stored.Category,
            RateType = stored.RateType,
            InterestRate = stored.InterestRate,
            RemainingTermYears = stored.RemainingTermYears,
            RemainingDebt = stored.RemainingDebt,
            Repayment = stored.Repayment,
            Note = stored.Note,
            VariableSubtype = stored.VariableSubtype,
            OtherVariableRateType = stored.OtherVariableRateType,
            RefinancingDate = stored.RefinancingDate is { } refinancing
                ? DateOnly.FromDateTime(refinancing)
                : null,
        };

    /// <summary>One <c>platform.loan</c> row, with its mortgage detail, as stored.</summary>
    private sealed record StoredLoan
    {
        public required Guid Id { get; init; }

        public required Guid? PropertyId { get; init; }

        public required string? Category { get; init; }

        public required string? RateType { get; init; }

        public required decimal? InterestRate { get; init; }

        public required int? RemainingTermYears { get; init; }

        public required decimal? RemainingDebt { get; init; }

        public required string? Repayment { get; init; }

        public required string? Note { get; init; }

        public required string? VariableSubtype { get; init; }

        public required string? OtherVariableRateType { get; init; }

        /// <summary><c>timestamptz</c>, which the caller's shape narrows to a calendar date.</summary>
        public required DateTime? RefinancingDate { get; init; }
    }

    // Named "errorCode": the Sentry scrubber drops an exact "code" key, the spelling OTP codes use.
    [LoggerMessage(
        EventId = 40,
        Level = LogLevel.Error,
        Message = "Loans: failed to read the caller's loans {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogReadFailed(string? errorCode, string dbMessage, string? hint);
}
