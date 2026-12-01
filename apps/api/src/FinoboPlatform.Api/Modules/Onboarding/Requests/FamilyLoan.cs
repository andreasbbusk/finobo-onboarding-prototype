using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>A loan from family.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FamilyLoan : StatedPaymentLoanInput
{
    internal override string Category => LoanCategories.FamilyLoan;
}
