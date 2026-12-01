using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>A consumer loan.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConsumerLoan : StatedPaymentLoanInput
{
    internal override string Category => LoanCategories.ConsumerLoan;
}
