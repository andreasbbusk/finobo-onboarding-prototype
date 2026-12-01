namespace FinoboPlatform.Core.Modules.Onboarding.Banks;

/// <summary>The banks a customer can pick from.</summary>
/// <param name="Banks">The real banks, in Danish alphabetical order.</param>
/// <param name="Other">HubSpot's option for a bank not listed; <see langword="null"/> where HubSpot offers none.</param>
public sealed record BankList(IReadOnlyList<BankOption> Banks, BankOption? Other);
