using System.Text.Json;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Address;

/// <summary>
/// The enrichment cache against real Postgres. The table is cross-user with no grant for
/// <c>authenticated</c>, so both operations run as the backend; as the caller, the write is <c>42501</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class EnrichmentCacheRepositoryTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stored_property_reads_back_as_the_property_that_was_stored()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(address, Property(), Tomorrow, Cancellation));
        var stored = await Cache(cache => cache.FindAsync(address, Cancellation));

        Assert.NotNull(stored);
        Assert.Equal("Njalsgade 21", stored.Address);
        Assert.Equal(2300, stored.ZipCode);
        Assert.Equal("København S", stored.City);
        Assert.Equal(92, stored.SquareMeters);
        Assert.Equal(3_850_000, stored.EstimatedValue);
        Assert.Equal("avm", stored.EstimatedValueSignal);
        Assert.Equal("100012345", stored.BbrNumber);
        Assert.Equal("raadtilbolig", stored.EnrichmentData!["provider"].GetString());
        Assert.Equal(Property().Facts, stored.Facts);
        Assert.Equal(Property().RegisteredLoans, stored.RegisteredLoans);
    }

    [Fact]
    public async Task A_stored_property_fills_the_bbr_column_beside_the_blob()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(address, Property(), Tomorrow, Cancellation));
        var row = await RowOf(address);

        Assert.Equal("100012345", row.BbrNumber);
        Assert.Equal(Tomorrow.UtcDateTime, row.ExpiresAt, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Danish_characters_survive_the_round_trip_unescaped()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(
            address, Property() with { City = "København Ø" }, Tomorrow, Cancellation));

        Assert.Contains("København Ø", (await RowOf(address)).PropertyData, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stored_property_writes_no_key_for_a_value_it_does_not_have()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(
            address,
            Property() with { EstimatedValueSource = null, EnrichmentData = null },
            Tomorrow,
            Cancellation));
        var data = (await RowOf(address)).PropertyData;

        Assert.DoesNotContain("estimatedValueSource", data, StringComparison.Ordinal);
        Assert.DoesNotContain("enrichmentData", data, StringComparison.Ordinal);
        Assert.Contains("propertyType", data, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_store_for_the_same_address_replaces_the_row_rather_than_appending()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(address, Property(), Tomorrow, Cancellation));
        var first = await RowOf(address);

        await Cache(cache => cache.StoreAsync(
            address,
            Property() with { BbrNumber = "100099999", EstimatedValue = 4_100_000 },
            NextWeek,
            Cancellation));
        var rows = await RowsOf(address);

        var replaced = Assert.Single(rows);
        Assert.Equal(first.Id, replaced.Id);
        Assert.Equal("100099999", replaced.BbrNumber);
        Assert.Equal(NextWeek.UtcDateTime, replaced.ExpiresAt, TimeSpan.FromSeconds(1));

        // The lookup orders on this, so it must mean when the blob was written; strictly greater, since
        // each write's transaction takes its own now().
        Assert.True(
            replaced.CreatedAt > first.CreatedAt,
            $"created_at was not refreshed: {replaced.CreatedAt:O} is not after {first.CreatedAt:O}");
    }

    [Fact]
    public async Task A_property_with_no_bbr_number_stores_a_null_column()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(
            address, Property() with { BbrNumber = null }, Tomorrow, Cancellation));

        Assert.Null((await RowOf(address)).BbrNumber);
        Assert.NotNull(await Cache(cache => cache.FindAsync(address, Cancellation)));
    }

    [Fact]
    public async Task A_lookup_after_a_second_store_answers_with_the_newest_blob()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(address, Property(), Tomorrow, Cancellation));
        await Cache(cache => cache.StoreAsync(
            address, Property() with { City = "Aarhus C", EstimatedValue = 4_100_000 }, NextWeek, Cancellation));

        var stored = await Cache(cache => cache.FindAsync(address, Cancellation));

        Assert.Equal("Aarhus C", stored?.City);
        Assert.Equal(4_100_000, stored?.EstimatedValue);
    }

    [Fact]
    public async Task A_second_row_for_the_same_address_is_refused_by_the_unique_index()
    {
        var address = await StoredRawAsync("""{"address":"Cached Street 1","zipCode":2300,"city":"K"}""");

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => StoredRawAsync("""{"address":"Cached Street 1","zipCode":2300,"city":"K"}""", address));

        Assert.Equal("23505", (refusal.InnerException as Npgsql.PostgresException)?.SqlState);
        Assert.Equal(
            "property_enrichment_cache_address_key",
            (refusal.InnerException as Npgsql.PostgresException)?.ConstraintName);
    }

    [Fact]
    public async Task An_address_nothing_was_stored_for_is_a_miss() =>
        Assert.Null(await Cache(cache => cache.FindAsync(NewAddress(), Cancellation)));

    [Fact]
    public async Task An_expired_row_is_a_miss()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(
            address, Property(), DateTimeOffset.UtcNow.AddMinutes(-1), Cancellation));

        Assert.Null(await Cache(cache => cache.FindAsync(address, Cancellation)));
    }

    [Theory]
    [InlineData("""{"address":"Cached Street 1","zipCode":"not-a-zip","city":"København"}""", "a zip that is not a number")]
    [InlineData("""{"address":"Cached Street 1","city":"København"}""", "a missing required key")]
    [InlineData("""{"address":"Cached Street 1","zipCode":0,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[]}""", "a zip outside the Danish range")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":10000,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[]}""", "a size over the contract's cap")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"estimatedValueSource":"bbr","registeredLoans":[]}""", "a value source the contract does not publish")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":3500000,"bbrNumber":null,"registeredLoans":[]}""", "an estimate stored without its signal")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":3500000,"estimatedValueSignal":"vur","bbrNumber":null,"registeredLoans":[]}""", "a signal the contract does not publish")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null}""", "a row stored before it carried the registered loans")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":null}""", "a null loan list")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[null]}""", "a null loan")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[{"category":"privatlaan","remainingDebt":364000,"interestRate":null,"remainingTermYears":null,"rateType":null,"variableSubtype":null,"refinancingDate":null,"lender":null,"lenderCvr":null,"registrationSubmitterCvr":null}]}""", "a loan category the contract does not publish")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[{"category":"realkredit","remainingDebt":364000,"interestRate":null,"remainingTermYears":51,"rateType":null,"variableSubtype":null,"refinancingDate":null,"lender":null,"lenderCvr":null,"registrationSubmitterCvr":null}]}""", "a loan term outside the contract range")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[{"category":"realkredit","remainingDebt":364000,"interestRate":null,"remainingTermYears":null}]}""", "a loan stored before it carried its rate type, subtype, date and lender")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[{"category":"realkredit","remainingDebt":364000,"interestRate":null,"remainingTermYears":null,"rateType":null,"variableSubtype":null,"refinancingDate":null,"lender":null}]}""", "a loan stored before it carried its lender and submitter CVR")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[{"category":"realkredit","remainingDebt":364000,"interestRate":null,"remainingTermYears":null,"rateType":"fixed","variableSubtype":null,"refinancingDate":null,"lender":null,"lenderCvr":null,"registrationSubmitterCvr":null}]}""", "a rate type the contract does not publish")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[{"category":"realkredit","remainingDebt":364000,"interestRate":null,"remainingTermYears":null,"rateType":"variabel","variableSubtype":"F1","refinancingDate":null,"lender":null,"lenderCvr":null,"registrationSubmitterCvr":null}]}""", "a variable subtype the contract does not publish")]
    public async Task A_stored_blob_the_contract_would_reject_is_a_miss(string stored, string why)
    {
        var address = await StoredRawAsync(stored);

        Assert.Null(await Cache(cache => cache.FindAsync(address, Cancellation)));
        Assert.NotEmpty(why);
    }

    [Theory]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[]}""")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":3500000,"estimatedValueSignal":"last_sale","bbrNumber":null,"registeredLoans":[]}""")]
    [InlineData("""{"address":"Cached Street 1","zipCode":2300,"city":"K","propertyType":null,"squareMeters":null,"estimatedValue":null,"bbrNumber":null,"registeredLoans":[{"category":"realkredit","remainingDebt":364000,"interestRate":null,"remainingTermYears":null,"rateType":"variabel","variableSubtype":"F_KORT","refinancingDate":"2028-01-01","lender":"Eksempel Realkredit","lenderCvr":"21832278","registrationSubmitterCvr":"64806815"}]}""")]
    public async Task A_stored_blob_the_contract_accepts_is_a_hit(string stored)
    {
        var address = await StoredRawAsync(stored);

        var found = await Cache(cache => cache.FindAsync(address, Cancellation));

        Assert.Equal("Cached Street 1", found?.Address);
    }

    [Fact]
    public async Task The_same_write_as_the_caller_is_refused_by_the_database()
    {
        var caller = await database.NewPersonAsync(Cancellation);
        var address = NewAddress();

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(() =>
            database.RunAsAuthenticated(
                caller.AuthUserId,
                async services =>
                {
                    var context = services.Context();
                    context.PropertyEnrichmentCaches.Add(new Infrastructure.Persistence.Entities.PropertyEnrichmentCache
                    {
                        Address = address,
                        PropertyData = """{"source":"raadtilbolig"}""",
                        ExpiresAt = Tomorrow.UtcDateTime,
                    });

                    await context.SaveChangesAsync(Cancellation);
                },
                Cancellation));

        Assert.Equal("42501", (refusal.InnerException as Npgsql.PostgresException)?.SqlState);
    }

    [Fact]
    public async Task The_repositorys_own_write_is_not_refused()
    {
        var address = NewAddress();

        await Cache(cache => cache.StoreAsync(address, Property(), Tomorrow, Cancellation));

        Assert.NotNull(await Cache(cache => cache.FindAsync(address, Cancellation)));
    }

    private static DateTimeOffset Tomorrow => DateTimeOffset.UtcNow.AddDays(1);

    private static DateTimeOffset NextWeek => DateTimeOffset.UtcNow.AddDays(7);

    /// <summary>A key no other test in the collection has used.</summary>
    private static string NewAddress() => $"berigelsesvej-{Guid.NewGuid():N}";

    private static EnrichedProperty Property() => new()
    {
        Address = "Njalsgade 21",
        ZipCode = 2300,
        City = "København S",
        PropertyType = "Ejerlejlighed",
        SquareMeters = 92,
        EstimatedValue = 3_850_000,
        EstimatedValueSignal = PropertyValueSignals.Avm,
        BbrNumber = "100012345",
        EnrichmentData = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["provider"] = JsonSerializer.SerializeToElement("raadtilbolig"),
        },
        Facts = new PropertyFacts
        {
            PublicValuation = 2_890_000,
            PublicValuationYear = 2020,
            LastPurchaseDate = new DateOnly(2022, 6, 10),
            ConstructionYear = 1936,
        },
        RegisteredLoans =
        [
            new()
            {
                Category = LoanCategories.Mortgage,
                RemainingDebt = 2_400_000,
                InterestRate = 4.38m,
                RemainingTermYears = 26,
                RateType = LoanRateTypes.Variable,
                VariableSubtype = LoanVariableSubtypes.FKort,
                RefinancingDate = new DateOnly(2028, 1, 1),
                Lender = "Eksempel Realkredit",
                LenderCvr = "21832278",
                RegistrationSubmitterCvr = "64806815",
            },
            new()
            {
                Category = LoanCategories.BankLoan,
                RemainingDebt = 364_000,
                InterestRate = null,
                RemainingTermYears = null,
                RateType = null,
                VariableSubtype = null,
                RefinancingDate = null,
                Lender = null,
                LenderCvr = null,
                RegistrationSubmitterCvr = null,
            },
        ],
    };

    /// <summary>Writes a blob the repository itself would not produce, and answers its key.</summary>
    /// <param name="propertyData">The stored blob.</param>
    /// <param name="under">The key to write it under, or <c>null</c> for an unused one.</param>
    private async Task<string> StoredRawAsync(string propertyData, string? under = null)
    {
        var address = under ?? NewAddress();

        await database.AddAsServiceRole(
            context => context.PropertyEnrichmentCaches.Add(
                new Infrastructure.Persistence.Entities.PropertyEnrichmentCache
                {
                    Address = address,
                    PropertyData = propertyData,
                    ExpiresAt = Tomorrow.UtcDateTime,
                }),
            Cancellation);

        return address;
    }

    private Task<Infrastructure.Persistence.Entities.PropertyEnrichmentCache> RowOf(string address) =>
        database.QueryAsServiceRole(services => services.Context().PropertyEnrichmentCaches
            .AsNoTracking()
            .SingleAsync(row => row.Address == address, Cancellation));

    /// <summary>Every row under the key, so a test can assert on how many there are.</summary>
    private Task<List<Infrastructure.Persistence.Entities.PropertyEnrichmentCache>> RowsOf(string address) =>
        database.QueryAsServiceRole(services => services.Context().PropertyEnrichmentCaches
            .AsNoTracking()
            .Where(row => row.Address == address)
            .ToListAsync(Cancellation));

    /// <summary>
    /// A bare container scope, because both methods open their own <see cref="PlatformScope"/> and a
    /// second transaction on one context is refused.
    /// </summary>
    private async Task<T> Cache<T>(Func<IEnrichmentCache, Task<T>> work)
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<IEnrichmentCache>());
    }

    /// <summary>
    /// The same for work with no result. The discarded <see cref="bool"/> is there because the
    /// analyzer asks for it rather than letting the overload return a bare <c>Task</c>.
    /// </summary>
    private Task<bool> Cache(Func<IEnrichmentCache, Task> work) =>
        Cache(async cache =>
        {
            await work(cache);

            return true;
        });
}
