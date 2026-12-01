namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>The directory one scaffold run wrote into, and its files keyed by relative path.</summary>
internal sealed record ScaffoldOutput(DirectoryInfo Directory, IReadOnlyDictionary<string, string> Files);
