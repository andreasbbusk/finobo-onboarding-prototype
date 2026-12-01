using FinoboPlatform.Infrastructure.Persistence.Entities;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Writes the valuation rows a case needs beside the one every subject is seeded with.</summary>
internal static class PlatformValuations
{
    /// <summary>One valuation with a supplied <c>created_at</c>, so a case can place it before or after the seeded row.</summary>
    /// <param name="source">One of the four <c>property_value_source_check</c> allows; any other is refused with <c>23514</c>.</param>
    internal static Task AddValuationAsync(
        this PlatformDatabaseFixture database,
        Guid propertyId,
        decimal value,
        string source,
        DateTime recordedAt,
        CancellationToken cancellationToken,
        Guid? id = null) =>
        database.AddAsServiceRole(
            context => context.PropertyValues.Add(new PropertyValue
            {
                Id = id ?? Guid.NewGuid(),
                PropertyId = propertyId,
                Value = value,
                Source = source,
                CreatedAt = recordedAt,
            }),
            cancellationToken);
}
