using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>A student loan.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class StudentLoan : StatedPaymentLoanInput
{
    internal override string Category => LoanCategories.StudentLoan;
}
