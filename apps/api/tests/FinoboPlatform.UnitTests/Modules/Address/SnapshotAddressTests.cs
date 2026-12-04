using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Address;

public sealed class SnapshotAddressTests
{
    [Fact]
    public async Task Search_and_enrichment_use_the_selected_unit_and_only_estimate_eligible_mortgages()
    {
        var path = Path.GetTempFileName();
        try
        {
            CreateSnapshot(path);
            await using var services = new ServiceCollection()
                .AddLogging()
                .AddPlatformRaadtilbolig(new RaadtilboligOptions { Seeded = true, AddressCatalogPath = path })
                .BuildServiceProvider();
            await using var scope = services.CreateAsyncScope();
            var provider = scope.ServiceProvider.GetRequiredService<IAddressProvider>();
            var cancellation = TestContext.Current.CancellationToken;

            var search = await provider.SearchAsync("EKSEMPELVEJ 5, 8000", cancellation);
            Assert.True(search.IsComplete);
            Assert.Equal(["dar-owner", "dar-rental"], search.Value!.Select(address => address.Id));

            var found = await provider.FindPropertyAsync("dar-owner", cancellation);
            Assert.True(found.IsComplete);
            var property = Assert.IsType<FinoboPlatform.Core.Modules.Address.Enrichment.EnrichedProperty>(found.Value);
            Assert.Equal("Eksempelvej 5, st. tv", property.Address);
            Assert.Equal("Ejerlejlighed", property.PropertyType);
            Assert.Equal(84, property.SquareMeters);
            Assert.Equal(2_610_000m, property.EstimatedValue);
            var loan = Assert.Single(property.RegisteredLoans);
            Assert.Equal(("realkredit", 1_566_000m, 5.36m, 25), (loan.Category, loan.RemainingDebt, loan.InterestRate, loan.RemainingTermYears));
            Assert.Null(loan.Lender);

            var rental = await provider.FindPropertyAsync("dar-rental", cancellation);
            Assert.True(rental.IsComplete);
            Assert.Equal(69, rental.Value!.SquareMeters);
            Assert.Null(rental.Value.EstimatedValue);
            Assert.Empty(rental.Value.RegisteredLoans);

            var addressOnly = await provider.FindPropertyAsync("dar-address-only", cancellation);
            Assert.True(addressOnly.IsComplete);
            Assert.Null(addressOnly.Value!.SquareMeters);
            Assert.Empty(addressOnly.Value.RegisteredLoans);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void CreateSnapshot(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE address (
                slug TEXT NOT NULL UNIQUE, normalized TEXT NOT NULL, label TEXT NOT NULL,
                type TEXT, area INTEGER, year INTEGER, price_per_m2 INTEGER, rented INTEGER NOT NULL
            );
            CREATE VIRTUAL TABLE address_search USING fts5(
                normalized, content='address', content_rowid='rowid', tokenize='trigram', detail=none
            );
            INSERT INTO address VALUES
                ('dar-owner', 'eksempelvej 5 st tv 8000 aarhus c', 'Eksempelvej 5, st. tv, 8000 Aarhus C', 'owner_apartment', 84, 1975, 31056, 0),
                ('dar-rental', 'eksempelvej 5 st th 8000 aarhus c', 'Eksempelvej 5, st. th, 8000 Aarhus C', 'owner_apartment', 69, 1975, 31056, 1),
                ('dar-address-only', 'eksempelvej 50 8000 aarhus c', 'Eksempelvej 50, 8000 Aarhus C', NULL, NULL, NULL, NULL, 0);
            INSERT INTO address_search(address_search) VALUES ('rebuild');
            """;
        command.ExecuteNonQuery();
    }
}
