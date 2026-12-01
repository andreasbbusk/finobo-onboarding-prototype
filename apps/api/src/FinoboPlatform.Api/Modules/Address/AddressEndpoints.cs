using System.ComponentModel.DataAnnotations;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Modules.Address.Requests;
using FinoboPlatform.Api.Modules.Address.Responses;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.AspNetCore.Http.HttpResults;
using CoreAddress = FinoboPlatform.Core.Modules.Address;

namespace FinoboPlatform.Api.Modules.Address;

/// <summary>The address module's HTTP surface. See <c>docs/api/modules/address.md</c>.</summary>
internal static class AddressEndpoints
{
    /// <summary>The issue raised when enrich answers without a suggested bank because the stored list could not be read.</summary>
    internal const string BankListUnreadableIssue =
        "Address lookup went on without a suggested bank: the bank list could not be read";

    /// <summary>Maps <c>GET /address/search</c> and <c>POST /address/enrich</c>.</summary>
    internal static void MapAddressEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var address = app.MapGroup(AddressRoutes.Address).WithTags(AddressRoutes.Tag);

        address.MapGet(AddressRoutes.Search, SearchAsync)
            .WithName(AddressRoutes.SearchOperation)
            .RequireRateLimiting(RateLimits.AddressSearch.Name);

        address.MapPost(AddressRoutes.Enrich, EnrichAsync)
            .WithName(AddressRoutes.EnrichOperation)
            .RequireRateLimiting(RateLimits.AddressEnrich.Name);
    }

    private static async Task<Ok<SearchAddressResponse>> SearchAsync(
        // Request validation enforces a query parameter's annotations too. Four characters is the
        // shortest street plus house number, so shorter input never costs a provider call.
        [MinLength(4)] string query,
        CoreAddress.AddressService addresses,
        CancellationToken cancellationToken)
    {
        var suggestions = await addresses.SearchAsync(query, cancellationToken);

        return TypedResults.Ok(SearchAddressResponse.From(suggestions));
    }

    private static async Task<Ok<EnrichAddressResponse>> EnrichAsync(
        EnrichAddressRequest body,
        CoreAddress.AddressService addresses,
        BankListService banks,
        IIssueReporter issues,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        var property = (await addresses.EnrichAsync(body.Slug, body.DisplayLabel, cancellationToken)).Property;
        var suggestedBank = await UnreadableBankList.OrNullAsync(
            () => banks.SuggestAsync(property.RegisteredLoans, cancellationToken),
            BankListUnreadableIssue,
            issues,
            loggerFactory.CreateLogger(typeof(AddressEndpoints)));

        return TypedResults.Ok(EnrichAddressResponse.From(property, suggestedBank));
    }
}
