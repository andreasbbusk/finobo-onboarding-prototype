using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// Order -1 keeps the shared fields ahead of each kind's own, which the serializer otherwise writes first.
// Each kind carries its own strict attribute, as it is not inherited, so a field only another kind takes is a 400.

/// <summary>One loan the caller already holds, with the fields its <c>category</c> takes.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "category")]
[JsonDerivedType(typeof(Mortgage), LoanCategories.Mortgage)]
[JsonDerivedType(typeof(BankLoan), LoanCategories.BankLoan)]
[JsonDerivedType(typeof(CarLoan), LoanCategories.CarLoan)]
[JsonDerivedType(typeof(ConsumerLoan), LoanCategories.ConsumerLoan)]
[JsonDerivedType(typeof(StudentLoan), LoanCategories.StudentLoan)]
[JsonDerivedType(typeof(FamilyLoan), LoanCategories.FamilyLoan)]
public abstract class LoanInput
{
    /// <summary>The client's own id for the loan. May be omitted; one is generated server-side.</summary>
    [JsonPropertyName("id")]
    [JsonPropertyOrder(-1)]
    public Guid? Id { get; set; }

    /// <summary>Outstanding principal in kroner.</summary>
    [JsonPropertyName("remainingDebt")]
    [JsonPropertyOrder(-1)]
    [Range(0d, DanishKroner.MaximumAmountBound)]
    [MaxDecimals(DanishKroner.Decimals)]
    public required decimal RemainingDebt { get; set; }

    /// <summary>Annual rate in percent, interest plus any contribution on the debt — 4.5, never 0.045.</summary>
    [JsonPropertyName("interestRate")]
    [JsonPropertyOrder(-1)]
    [Range(0d, Percent.Whole)]
    [MaxDecimals(InterestRates.Decimals)]
    public required decimal InterestRate { get; set; }

    /// <summary>The kind's wire spelling, which the <c>category</c> discriminator carries.</summary>
    internal abstract string Category { get; }

    // Settled once per request, here or by the calculation step's fresh id: the loan write and the
    // calculator run both reference the loan, and they have to name the same one.
    /// <summary>The loan as the domain is told about it, carrying the id it will be stored under.</summary>
    internal OnboardingLoan ToLoan() => ToLoan(Id ?? Guid.NewGuid());

    /// <summary>The loan under <paramref name="id"/>, with none of the fields only some kinds take.</summary>
    private protected virtual OnboardingLoan ToLoan(Guid id) =>
        new(
            id,
            Category,
            RemainingDebt,
            InterestRate,
            RemainingTermYears: null,
            RateType: null,
            Repayment: null,
            Note: null,
            VariableSubtype: null,
            OtherVariableRateType: null,
            RefinancingDate: null);
}
