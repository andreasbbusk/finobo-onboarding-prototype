namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>What <see cref="AuthProbes.CallerProbe"/> answers with.</summary>
internal sealed record CallerView(Guid UserId, string? Email, string AccessToken);
