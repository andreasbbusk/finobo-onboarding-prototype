using System.Reflection;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Onboarding.Requests;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>The loan kinds the wire takes, read from the discriminators so a kind added there is covered.</summary>
internal static class WireLoanKinds
{
    private static readonly Dictionary<string, Type> InputTypes = typeof(LoanInput)
        .GetCustomAttributes<JsonDerivedTypeAttribute>()
        .ToDictionary(derived => (string)derived.TypeDiscriminator!, derived => derived.DerivedType);

    /// <summary>Each kind's <c>category</c> spelling.</summary>
    internal static IReadOnlyCollection<string> Categories => InputTypes.Keys;

    /// <summary>Whether the kind is a loan on the home, the only kind that takes a term, <c>rateType</c> and <c>repayment</c>.</summary>
    internal static bool IsHomeLoan(string category) => InputTypes[category].IsAssignableTo(typeof(HomeLoanInput));
}
