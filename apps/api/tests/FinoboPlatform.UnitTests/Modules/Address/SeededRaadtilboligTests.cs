using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>
/// The seeded Raadtilbolig through the real registration and client: the seed answers at the socket, so the token,
/// the transport and the mapper run as they do against the real API.
/// </summary>
public sealed class SeededRaadtilboligTests : IDisposable
{
    private readonly ServiceProvider _provider = new ServiceCollection()
        .AddLogging()
        .AddPlatformRaadtilbolig(new RaadtilboligOptions { Seeded = true })
        .BuildServiceProvider();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_finds_a_seeded_home_by_part_of_its_address_whatever_the_case()
    {
        var result = await Provider().SearchAsync("TESTVEJ 12", Cancellation);

        var suggestion = Assert.Single(result.Value!);
        Assert.True(result.IsComplete);
        Assert.Equal(("testvej-12-8000-aarhus-c", "Testvej 12, 8000 Aarhus C"), (suggestion.Id, suggestion.DisplayLabel));
    }

    [Fact]
    public async Task Search_for_an_address_the_seed_lacks_finds_nothing_and_is_no_failure()
    {
        var result = await Provider().SearchAsync("Findesikkevej 1", Cancellation);

        Assert.True(result.IsComplete);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task A_seeded_home_maps_to_its_facts_and_its_loans_with_their_cvrs()
    {
        var result = await Provider().FindPropertyAsync("testvej-12-8000-aarhus-c", Cancellation);

        var property = result.Value!;
        Assert.True(result.IsComplete);
        Assert.Equal(("Testvej 12", 8000, 142), (property.Address, property.ZipCode, property.SquareMeters));
        Assert.Equal(["realkredit", "banklaan"], property.RegisteredLoans.Select(loan => loan.Category));
        Assert.Equal("61126228", property.RegisteredLoans[1].LenderCvr);
    }

    [Fact]
    public async Task A_broad_search_stops_at_ten_suggestions()
    {
        var result = await Provider().SearchAsync("vej", Cancellation);

        Assert.True(result.IsComplete);
        Assert.Equal(10, result.Value!.Count);
    }

    [Theory]
    [InlineData("ELMEVEJ  20, 6000", "elmevej-20-6000-kolding", "Elmevej 20, 6000 Kolding")]
    [InlineData("STÅLKAJEN  2, 9990", "stalkajen-2-9990-skagen", "Stålkajen 2, 9990 Skagen")]
    [InlineData("RØDEGÅRDSTI  24, 9990", "rodegardsti-24-9990-skagen", "Rødegårdsti 24, 9990 Skagen")]
    public async Task A_jutland_top_up_address_can_be_found_and_has_registered_loans(string query, string slug, string label)
    {
        var provider = Provider();
        var search = await provider.SearchAsync(query, Cancellation);

        Assert.True(search.IsComplete);
        Assert.Contains(search.Value!, suggestion => suggestion.Id == slug && suggestion.DisplayLabel == label);

        var property = await provider.FindPropertyAsync(slug, Cancellation);

        Assert.True(property.IsComplete);
        Assert.Contains(property.Value!.RegisteredLoans, loan => loan.Category == "realkredit");
    }

    [Fact]
    public async Task A_slug_the_seed_lacks_is_a_miss()
    {
        var result = await Provider().FindPropertyAsync("findesikkevej-1-8000-aarhus-c", Cancellation);

        Assert.Null(result.Value);
        Assert.True(result.IsComplete);
    }

    /// <summary>Disposes the container the provider came from.</summary>
    public void Dispose() => _provider.Dispose();

    // From a scope, as a request resolves it.
    private IAddressProvider Provider() => _provider.CreateScope().ServiceProvider.GetRequiredService<IAddressProvider>();
}
