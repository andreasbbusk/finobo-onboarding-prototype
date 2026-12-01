using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>A <c>banklaan</c>: a loan on the home from a bank.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class BankLoan : HomeLoanInput
{
    internal override string Category => LoanCategories.BankLoan;
}
