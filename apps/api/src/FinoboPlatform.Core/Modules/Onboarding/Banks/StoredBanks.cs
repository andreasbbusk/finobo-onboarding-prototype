namespace FinoboPlatform.Core.Modules.Onboarding.Banks;

/// <summary>What <c>platform.bank</c> holds.</summary>
/// <param name="Banks">In no particular order.</param>
/// <param name="RefreshedAt">When the rows were written; <see langword="null"/> while there are none.</param>
public sealed record StoredBanks(IReadOnlyList<BankOption> Banks, DateTimeOffset? RefreshedAt);
