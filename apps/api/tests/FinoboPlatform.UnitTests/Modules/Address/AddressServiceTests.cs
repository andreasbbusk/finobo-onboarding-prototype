using System.Diagnostics;
using System.Net;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Address;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>The address service: what it answers and what it caches. <c>AddressEndpointTests</c> covers the endpoint.</summary>
public sealed class AddressServiceTests
{
    private const string Slug = "njalsgade-21-2300-kobenhavn-s";

    private const string Label = "Njalsgade 21, 2300 København S";

    private static readonly DateTimeOffset Now = new(2026, 8, 23, 12, 0, 0, TimeSpan.Zero);

    private static readonly Dictionary<string, (AddressProviderFailure Failure, bool IsOutage)> FailureRows = new()
    {
        ["a timeout"] = (new(AddressProviderFailureKind.Timeout), true),
        ["no connection"] = (new(AddressProviderFailureKind.Network), true),
        ["a 503"] = (new(AddressProviderFailureKind.Http) { Status = 503 }, true),
        ["a 400"] = (new(AddressProviderFailureKind.Http) { Status = 400 }, false),
        ["a 401"] = (new(AddressProviderFailureKind.Http) { Status = 401 }, false),
        ["a 429"] = (new(AddressProviderFailureKind.Http) { Status = 429 }, false),
        ["a body that is not JSON"] = (new(AddressProviderFailureKind.InvalidBody), false),
        ["a shape that moved"] = (new(AddressProviderFailureKind.UnexpectedShape), false),
        ["no credentials"] = (new(AddressProviderFailureKind.NotConfigured), false),
    };

    public static TheoryData<string> Failures => [.. FailureRows.Keys];

    private readonly ScriptedAddressProvider _provider = new();

    private readonly ScriptedEnrichmentCache _cache = new();

    private readonly RecordingIssueReporter _issues = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_search_hands_back_what_the_provider_matched()
    {
        _provider.Suggestions = AddressProviderResults.Found<IReadOnlyList<AddressSuggestion>>(
            [Suggestion(Slug)]);

        var suggestions = await Service().SearchAsync("njalsgade 21", Cancellation);

        Assert.Equal(Slug, Assert.Single(suggestions).Id);
        Assert.Equal("njalsgade 21", Assert.Single(_provider.Searched));
    }

    [Fact]
    public async Task A_search_the_provider_could_not_answer_is_a_bad_gateway()
    {
        var cause = new InvalidOperationException("upstream");
        _provider.Suggestions = AddressProviderResults.Failed<IReadOnlyList<AddressSuggestion>>(
            new AddressProviderFailure(AddressProviderFailureKind.Http) { Status = 503, Cause = cause });

        var refused = await Assert.ThrowsAsync<BadGatewayException>(
            () => Service().SearchAsync("njalsgade", Cancellation));

        Assert.Equal("Address search failed", refused.Message);
        Assert.Same(cause, refused.InnerException);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_failed_search_marks_its_bad_gateway_as_the_providers_outage_only_for_an_outage(string failure)
    {
        var (refusal, isOutage) = FailureRows[failure];
        _provider.Suggestions = AddressProviderResults.Failed<IReadOnlyList<AddressSuggestion>>(refusal);

        var refused = await Assert.ThrowsAsync<BadGatewayException>(
            () => Service().SearchAsync("njalsgade", Cancellation));

        Assert.Equal(isOutage, refused.IsProviderOutage);
    }

    [Fact]
    public async Task A_query_the_provider_would_refuse_is_a_bad_request_it_never_sees()
    {
        var refused = await Assert.ThrowsAsync<BadRequestException>(
            () => Service().SearchAsync("njalsgade 21/1", Cancellation));

        Assert.Equal(AddressMessages.QueryNotSearchable, refused.Message);
        Assert.Empty(_provider.Searched);
    }

    [Fact]
    public async Task A_cached_property_is_answered_without_calling_the_provider()
    {
        _cache.Cached = AddressFixtures.Property("Cached Street 1");

        var property = (await Service().EnrichAsync(Slug, displayLabel: null, Cancellation)).Property;

        Assert.Equal("Cached Street 1", property.Address);
        Assert.Empty(_provider.LookedUp);
        Assert.Empty(_cache.Stored);
    }

    [Fact]
    public async Task An_uncached_property_is_fetched_and_then_stored()
    {
        var property = (await Service().EnrichAsync(Slug, displayLabel: null, Cancellation)).Property;

        Assert.Equal(Slug, Assert.Single(_provider.LookedUp));
        var written = Assert.Single(_cache.Stored);
        Assert.Equal(Slug, written.Address);
        Assert.Same(property, written.Property);
    }

    [Fact]
    public async Task A_stored_property_expires_30_days_out()
    {
        await Service().EnrichAsync(Slug, displayLabel: null, Cancellation);

        Assert.Equal(Now.AddDays(30), Assert.Single(_cache.Stored).ExpiresAt);
    }

    [Fact]
    public async Task A_partial_answer_is_answered_as_it_came_unstored_and_unreported()
    {
        var partial = AddressFixtures.Property();
        _provider.Property = AddressProviderResults.Partial(partial);

        var property = (await Service().EnrichAsync(Slug, Label, Cancellation)).Property;

        Assert.Same(partial, property);
        Assert.Empty(_cache.Stored);
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_lookup_the_provider_refused_is_answered_from_the_pick_with_its_failure_unstored_with_one_error_naming_the_slug()
    {
        var refusal = new AddressProviderFailure(AddressProviderFailureKind.Http) { Status = 429 };
        _provider.Property = AddressProviderResults.Failed<EnrichedProperty>(refusal);

        var enrichment = await Service().EnrichAsync(Slug, Label, Cancellation);
        var property = enrichment.Property;

        Assert.Equal(("Njalsgade 21", 2300, "København S"), (property.Address, property.ZipCode, property.City));
        Assert.True(enrichment.ProviderFailed);
        Assert.Empty(_cache.Stored);
        var issue = Assert.Single(_issues.Captured);
        Assert.True(issue.IsError);
        Assert.Equal(
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["kind"] = "http", ["status"] = 429, ["slug"] = Slug },
            issue.Context);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_lookup_the_provider_could_not_answer_raises_an_error_only_when_the_failure_is_ours(string failure)
    {
        var (refusal, isOutage) = FailureRows[failure];
        _provider.Property = AddressProviderResults.Failed<EnrichedProperty>(refusal);

        var property = (await Service().EnrichAsync(Slug, Label, Cancellation)).Property;

        Assert.Equal("Njalsgade 21", property.Address);
        Assert.Equal(isOutage ? 0 : 1, _issues.Captured.Count);
    }

    // Through the real adapter, so the deadline that ends the lookup is the one production has.
    [Fact]
    public async Task A_property_lookup_that_never_answers_is_answered_from_the_pick_after_one_attempt_and_raises_nothing()
    {
        using var raadtilbolig = RaadtilboligTestHost.With(
            RaadtilboligTestHost.IssuingThen(async (_, token) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);

                throw new UnreachableException();
            }),
            configure: options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(50);
                options.TotalTimeout = TimeSpan.FromMilliseconds(300);
            });
        var service = new AddressService(raadtilbolig.Provider, _cache, new FixedClock(Now), _issues);

        var property = (await service
            .EnrichAsync(Slug, Label, Cancellation)
            .WaitAsync(TimeSpan.FromSeconds(5), Cancellation)).Property;

        Assert.Equal("Njalsgade 21", property.Address);
        Assert.Single(raadtilbolig.ApiCalls);
        Assert.Empty(_issues.Captured);
    }

    // The token arrives in time but late, so only a deadline that also spans the token ends the lookup by TotalTimeout.
    [Fact]
    public async Task A_slow_token_then_a_hanging_property_lookup_is_answered_from_the_pick_at_the_call_deadline()
    {
        var totalTimeout = TimeSpan.FromSeconds(1);
        var tokenDelay = TimeSpan.FromMilliseconds(800);
        using var raadtilbolig = RaadtilboligTestHost.With(
            new RecordingHttpHandler(async (request, token) =>
            {
                if (RaadtilboligTestHost.IsTokenCall(request))
                {
                    await Task.Delay(tokenDelay, token);

                    return RecordingHttpHandler.Response(HttpStatusCode.OK, RaadtilboligTestHost.IssuedToken);
                }

                await Task.Delay(Timeout.InfiniteTimeSpan, token);

                throw new UnreachableException();
            }),
            configure: options => options.TotalTimeout = totalTimeout);
        var service = new AddressService(raadtilbolig.Provider, _cache, new FixedClock(Now), _issues);
        var elapsed = Stopwatch.StartNew();

        var property = (await service
            .EnrichAsync(Slug, Label, Cancellation)
            .WaitAsync(TimeSpan.FromSeconds(5), Cancellation)).Property;

        Assert.True(elapsed.Elapsed < totalTimeout + (tokenDelay / 2), $"answered after {elapsed.Elapsed}");
        Assert.Equal("Njalsgade 21", property.Address);
        Assert.Single(raadtilbolig.ApiCalls);
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_property_the_provider_has_not_got_is_answered_from_the_pick_with_its_miss_unstored_and_unreported()
    {
        var miss = new AddressProviderMiss(IsUnresolved: true) { CandidateTypes = ["housing_cooperative"] };
        _provider.Property = AddressProviderResults.Missing<EnrichedProperty>(miss);

        var enrichment = await Service().EnrichAsync(Slug, Label, Cancellation);

        Assert.Equal("Njalsgade 21", enrichment.Property.Address);
        Assert.Same(miss, enrichment.Miss);
        Assert.False(enrichment.ProviderFailed);
        Assert.Empty(_cache.Stored);
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_miss_on_a_pick_that_reads_as_no_address_is_still_a_404()
    {
        _provider.Property = AddressProviderResults.Missing<EnrichedProperty>(AddressProviderMiss.NoKnownProperty);

        var missing = await Assert.ThrowsAsync<NotFoundException>(
            () => Service().EnrichAsync("missing-property", "not an address", Cancellation));

        Assert.Equal("Property not found", missing.Message);
        Assert.Empty(_cache.Stored);
    }

    [Theory]
    [InlineData(AddressProviderFailureKind.Timeout, null, true)]
    [InlineData(AddressProviderFailureKind.Http, 401, false)]
    public async Task A_failure_on_a_pick_that_reads_as_no_address_is_still_a_bad_gateway_and_raises_nothing_itself(
        AddressProviderFailureKind kind,
        int? status,
        bool isOutage)
    {
        var cause = new TimeoutException();
        _provider.Property = AddressProviderResults.Failed<EnrichedProperty>(
            new AddressProviderFailure(kind) { Status = status, Cause = cause });

        var refused = await Assert.ThrowsAsync<BadGatewayException>(
            () => Service().EnrichAsync("missing-property", displayLabel: null, Cancellation));

        Assert.Equal("Address enrichment failed", refused.Message);
        Assert.Equal(isOutage, refused.IsProviderOutage);
        Assert.Same(cause, refused.InnerException);
        Assert.Empty(_cache.Stored);
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_slug_of_nothing_but_whitespace_is_a_bad_request()
    {
        var refused = await Assert.ThrowsAsync<BadRequestException>(
            () => Service().EnrichAsync("   ", displayLabel: null, Cancellation));

        Assert.Equal("slug is required", refused.Message);
        Assert.Empty(_cache.Read);
        Assert.Empty(_provider.LookedUp);
    }

    [Fact]
    public async Task A_slug_the_provider_could_not_have_issued_is_a_bad_request_nothing_else_sees()
    {
        var refused = await Assert.ThrowsAsync<BadRequestException>(
            () => Service().EnrichAsync("a/b", Label, Cancellation));

        Assert.Equal(AddressMessages.SlugMalformed, refused.Message);
        Assert.Empty(_cache.Read);
        Assert.Empty(_provider.LookedUp);
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_padded_slug_is_trimmed_before_anything_else_sees_it()
    {
        await Service().EnrichAsync($"  {Slug}  ", displayLabel: null, Cancellation);

        Assert.Equal(Slug, Assert.Single(_cache.Read));
        Assert.Equal(Slug, Assert.Single(_provider.LookedUp));
        Assert.Equal(Slug, Assert.Single(_cache.Stored).Address);
    }

    private AddressService Service() => new(_provider, _cache, new FixedClock(Now), _issues);

    private static AddressSuggestion Suggestion(string slug) => new(slug, "Njalsgade 21, 2300 København S")
    {
        Address = "Njalsgade 21",
        ZipCode = 2300,
        City = "København S",
    };
}
