using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Person;

/// <summary>
/// <c>platform.save_contact_with_consents</c> — contact PII and the consent that permits
/// holding it are written together or not at all, the database-level half of a GDPR promise
/// that two separate statements used to break. Inside a <c>PlatformScope</c> the rollback is
/// the transaction's, so what the refusal cases pin is the product-visible outcome rather than
/// the function's own atomicity. "The PII is absent" is asserted against the person's previous
/// values rather than against null, because the provisioner already puts the signup email on
/// the row.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class ContactConsentTests(PlatformDatabaseFixture database)
{
    private const string OneConsent =
        """[{"consent_type":"marketing_information","granted":true}]""";

    private const string TwoConsents =
        """
        [{"consent_type":"marketing_information","granted":true},
         {"consent_type":"one_to_one","granted":false}]
        """;

    private const string NoConsents = "[]";

    /// <summary>
    /// Outside <c>consent_event_consent_type_chk</c>, so the consent insert
    /// fails after the person update has already been issued.
    /// </summary>
    private const string UnacceptedConsentType =
        """[{"consent_type":"telepathy","granted":true}]""";

    /// <summary>
    /// The only seeded version whose <c>effective_from</c> has passed — the other tests in this
    /// collection schedule 2098 and 2099 deliberately, so this stays the current one.
    /// </summary>
    private const string CurrentPolicyVersion = "v25-06-2026";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Contact_details_and_their_consent_events_are_written_by_the_same_call()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await SaveContact(person, Contact(TwoConsents, "ada.basic@finobo.test", phone: "+4530303030"));

        var stored = await ContactOf(person);
        var consents = await ConsentsOf(person);

        Assert.Equal(new StoredContact("Ada", "Lovelace", "ada.basic@finobo.test", "+4530303030"), stored);
        Assert.Equal(
            [
                new Consent("marketing_information", true, "signup_form", CurrentPolicyVersion),
                new Consent("one_to_one", false, "signup_form", CurrentPolicyVersion),
            ],
            consents);
    }

    [Fact]
    public async Task Contact_details_are_refused_when_no_consent_accompanies_them()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var before = await ContactOf(person);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            SaveContact(person, Contact(NoConsents, "ada.no-consent@finobo.test")));

        var afterRefusal = await ContactOf(person);
        var consentsAfterRefusal = await ConsentsOf(person);

        await SaveContact(person, Contact(OneConsent, "ada.no-consent@finobo.test"));
        var afterConsent = await ContactOf(person);

        Assert.Equal("22023", refusal.SqlState);
        Assert.Equal("p_consents must be a non-empty jsonb array", refusal.MessageText);
        Assert.Equal(before, afterRefusal);
        Assert.Empty(consentsAfterRefusal);
        Assert.Equal("Ada", afterConsent.FirstName);
    }

    [Fact]
    public async Task Contact_details_do_not_survive_a_consent_type_the_schema_rejects()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var before = await ContactOf(person);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            SaveContact(person, Contact(UnacceptedConsentType, "ada.bad-consent@finobo.test")));

        var after = await ContactOf(person);
        var consents = await ConsentsOf(person);

        Assert.Equal("23514", refusal.SqlState);
        Assert.Equal("consent_event_consent_type_chk", refusal.ConstraintName);
        Assert.Equal(before, after);
        Assert.Empty(consents);
    }

    [Fact]
    public async Task A_second_save_overwrites_the_person_and_appends_its_consents()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await SaveContact(person, Contact(OneConsent, "ada.overwrite@finobo.test", phone: "+4530303030"));
        var withPhone = await ContactOf(person);

        await SaveContact(person, Contact(OneConsent, "ada.overwrite@finobo.test"));
        var withoutPhone = await ContactOf(person);
        var consents = await ConsentsOf(person);

        Assert.Equal("+4530303030", withPhone.Phone);
        Assert.Null(withoutPhone.Phone);
        Assert.Equal(2, consents.Count);
    }

    // Distinct per test: person_email_unique_idx now means two subjects cannot share
    // "ada@finobo.test" the way every test here used to, and this collection's tests
    // run against one shared database.
    private static ContactConsentWrite Contact(string consentsJson, string email, string? phone = null) => new(
        FirstName: "Ada",
        LastName: "Lovelace",
        Email: email,
        ConsentsJson: consentsJson,
        Source: "signup_form",
        Phone: phone);

    private Task SaveContact(PlatformPerson person, ContactConsentWrite contact) =>
        database.RunAsServiceRole(services => services.GetRequiredService<OnboardingRpc>()
            .SaveContactWithConsents(person.PersonId, contact, Cancellation));

    private Task<StoredContact> ContactOf(PlatformPerson person) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .Where(row => row.Id == person.PersonId)
            .Select(row => new StoredContact(row.FirstName, row.LastName, row.Email, row.Phone))
            .SingleAsync(Cancellation));

    /// <summary>
    /// The person's consent events, ordered by consent type rather than <c>created_at</c>: the
    /// events of one call share a timestamp, so time is not a stable order for them.
    /// </summary>
    private async Task<IReadOnlyList<Consent>> ConsentsOf(PlatformPerson person)
    {
        var consents = await database.QueryAsServiceRole(async services => await services.Context().ConsentEvents
            .AsNoTracking()
            .Where(row => row.PersonId == person.PersonId)
            .Select(row => new Consent(row.ConsentType, row.Granted, row.Source, row.PolicyVersion))
            .ToListAsync(Cancellation));

        return [.. consents.OrderBy(row => row.ConsentType, StringComparer.Ordinal)];
    }

    private sealed record StoredContact(string? FirstName, string? LastName, string? Email, string? Phone);

    private sealed record Consent(string ConsentType, bool Granted, string Source, string PolicyVersion);
}
