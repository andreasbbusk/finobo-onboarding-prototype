namespace FinoboPlatform.Api.Modules.Stub;

/// <summary>
/// Maps every stub: a temporary endpoint answering with fixed data until the real one ships.
/// Each stub is one folder here. See <c>.agents/skills/stub-endpoint/SKILL.md</c>.
/// </summary>
internal static class StubEndpoints
{
    /// <summary>Maps the stubs, one line per stub folder. Shared by <c>Program.cs</c> and the contract tests.</summary>
    internal static void MapStubEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
    }
}
