using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// Order 1 keeps these after the fields every home loan takes, which the serializer otherwise writes after them.

/// <summary>A <c>realkredit</c> loan.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class Mortgage : HomeLoanInput
{
    /// <summary>The F-number or product name of a variable mortgage. May be omitted.</summary>
    // The null-tolerant variant: [AllowedValues] rejects null, which would fail an
    // absent optional enum. See docs/api/reference/schema-emission.md.
    [JsonPropertyName("variableSubtype")]
    [JsonPropertyOrder(1)]
    [OptionalAllowedValues(
        LoanVariableSubtypes.F1,
        LoanVariableSubtypes.F2,
        LoanVariableSubtypes.F3,
        LoanVariableSubtypes.F4,
        LoanVariableSubtypes.F5,
        LoanVariableSubtypes.F10,
        LoanVariableSubtypes.FKort,
        LoanVariableSubtypes.RenteMax,
        LoanVariableSubtypes.FlexT,
        LoanVariableSubtypes.FlexLife,
        LoanVariableSubtypes.Other)]
    public string VariableSubtype { get; set; } = null!;

    /// <summary>The caller's own words, where the subtype is <c>OTHER</c>, at most 120 characters. May be omitted.</summary>
    [JsonPropertyName("otherVariableRateType")]
    [JsonPropertyOrder(1)]
    [MaxLength(LeadFieldLengths.OtherVariableRateType)]
    public string OtherVariableRateType { get; set; } = null!;

    /// <summary>
    /// Next refinancing as a calendar date, <c>YYYY-MM-DD</c>. A full timestamp is rejected. May be omitted.
    /// </summary>
    [JsonPropertyName("refinancingDate")]
    [JsonPropertyOrder(1)]
    public DateOnly? RefinancingDate { get; set; }

    internal override string Category => LoanCategories.Mortgage;

    private protected override OnboardingLoan ToLoan(Guid id) =>
        base.ToLoan(id) with
        {
            VariableSubtype = VariableSubtype,
            OtherVariableRateType = OtherVariableRateType,
            RefinancingDate = RefinancingDate,
        };
}
