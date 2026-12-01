namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// One test subject: the person id keys every domain row, and the account id is what
/// <c>auth.uid()</c> returns.
/// </summary>
internal sealed record PlatformPerson(Guid AuthUserId, Guid PersonId)
{
    /// <summary>The address on the person row, where the harness seeded one.</summary>
    internal string? Email { get; init; }
}
