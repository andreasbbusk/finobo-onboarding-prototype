using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Person;

/// <summary>
/// <c>platform.append_consent_event</c>, the one reachable function that runs as the person. The
/// person comes from <c>auth.uid()</c>, the version from <c>get_current_consent_policy_version()</c>,
/// and events accumulate rather than being replaced, since the history exists to be audited.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class ConsentEventTests(PlatformDatabaseFixture database)
{
    private const string MarketingConsent = "marketing_information";

    private const string ServiceConsent = "customer_service_communication";

    private const string Source = "preference_center";

    /// <summary>The only seeded consent policy version whose <c>effective_from</c> has passed.</summary>
    private const string CurrentPolicyVersion = "v25-06-2026";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Consent_events_accumulate_and_carry_the_policy_version_in_force()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var granted = await Append(person, MarketingConsent, granted: true);
        var withdrawn = await Append(person, MarketingConsent, granted: false);

        Assert.Equal(2, await ConsentCountOf(person));
        Assert.NotEqual(granted.Id, withdrawn.Id);
        Assert.True(granted.Granted);
        Assert.False(withdrawn.Granted);
        Assert.Equal(CurrentPolicyVersion, granted.PolicyVersion);
        Assert.Equal(CurrentPolicyVersion, withdrawn.PolicyVersion);
        Assert.Equal(Source, granted.Source);
    }

    [Fact]
    public async Task The_consent_lands_on_the_person_the_scope_belongs_to()
    {
        var first = await database.NewPersonAsync(Cancellation);
        var second = await database.NewPersonAsync(Cancellation);

        var appendedForFirst = await Append(first, MarketingConsent, granted: true);
        var appendedForSecond = await Append(second, ServiceConsent, granted: true);

        Assert.Equal(first.PersonId, appendedForFirst.PersonId);
        Assert.Equal(second.PersonId, appendedForSecond.PersonId);
        Assert.Equal(1, await ConsentCountOf(first));
        Assert.Equal(1, await ConsentCountOf(second));
    }

    [Fact]
    public async Task A_caller_with_no_person_row_is_refused_by_name()
    {
        var stranger = new PlatformPerson(Guid.NewGuid(), Guid.Empty);
        var person = await database.NewPersonAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            Append(stranger, MarketingConsent, granted: true));

        var appended = await Append(person, MarketingConsent, granted: true);

        Assert.Equal("P0002", refusal.SqlState);
        Assert.Equal("person not found", refusal.MessageText);
        Assert.Equal(person.PersonId, appended.PersonId);
    }

    private Task<ConsentEvent> Append(PlatformPerson person, string consentType, bool granted) =>
        database.QueryAsAuthenticated(
            person.AuthUserId,
            services => services.GetRequiredService<ConsentRpc>()
                .AppendConsentEvent(consentType, granted, Source, Cancellation),
            Cancellation);

    private Task<int> ConsentCountOf(PlatformPerson person) =>
        database.QueryAsServiceRole(services => services.Context().ConsentEvents
            .CountAsync(row => row.PersonId == person.PersonId, Cancellation));
}
