using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>A car loan.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CarLoan : StatedPaymentLoanInput
{
    internal override string Category => LoanCategories.CarLoan;
}
