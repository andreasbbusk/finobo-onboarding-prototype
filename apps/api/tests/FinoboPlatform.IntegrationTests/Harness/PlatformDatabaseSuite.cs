using Xunit;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// Groups every test that needs the database, so the container starts once per run rather than
/// per class; a collection rather than an assembly fixture, so tests without a database pay nothing.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PlatformDatabaseSuite : ICollectionFixture<PlatformDatabaseFixture>
{
    /// <summary>The collection name every such test class names in its <c>[Collection]</c>.</summary>
    public const string Name = "platform-database";
}
