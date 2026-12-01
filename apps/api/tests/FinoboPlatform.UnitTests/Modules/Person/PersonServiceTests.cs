using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Person;

/// <summary>
/// What the person service makes of the store's answers. Messages are literals, because a
/// constant compared with itself lets a renamed wire text pass.
/// </summary>
public sealed class PersonServiceTests
{
    private static readonly PersonProfile Stored = new()
    {
        Id = Guid.Parse("3f0b6d5a-9d2e-4d55-9f6f-2c9b6a1e4f77"),
        FirstName = "Åse",
        LastName = "Bjørnholm-Ærø",
        Address = null,
        ZipCode = null,
        City = null,
        Email = "aase@finobo.dk",
        Phone = null,
    };

    private readonly RecordingPersonRepository _repository = new();

    private PersonService Service => new(_repository);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_profile_is_answered_as_the_store_holds_it()
    {
        _repository.Profile = Stored;

        Assert.Same(Stored, await Service.GetPersonAsync(Guid.NewGuid(), Cancellation));
    }

    [Fact]
    public async Task A_missing_person_row_is_a_404_that_names_signup()
    {
        var failure = await Assert.ThrowsAsync<NotFoundException>(
            () => Service.GetPersonAsync(Guid.NewGuid(), Cancellation));

        Assert.Equal("Person not found — complete signup before accessing your profile", failure.Message);
    }

    [Fact]
    public async Task An_update_that_matches_no_row_is_a_404_that_names_signup()
    {
        var failure = await Assert.ThrowsAsync<NotFoundException>(
            () => Service.UpdatePersonAsync(Guid.NewGuid(), new PersonPatch(), Cancellation));

        Assert.Equal("Person not found — complete signup before updating your profile", failure.Message);
    }

    [Fact]
    public async Task Consents_are_completed_to_one_entry_per_type_in_display_order()
    {
        _repository.Recorded = [new ConsentDecision(ConsentType.OneToOne, true)];

        var consents = await Service.ListConsentsAsync(Guid.NewGuid(), Cancellation);

        Assert.Equal(
            [
                new ConsentDecision(ConsentType.MarketingInformation, false),
                new ConsentDecision(ConsentType.CustomerServiceCommunication, false),
                new ConsentDecision(ConsentType.OneToOne, true),
            ],
            consents);
    }

    [Fact]
    public async Task A_recorded_withdrawal_is_not_replaced_by_the_default()
    {
        _repository.Recorded = [new ConsentDecision(ConsentType.MarketingInformation, false)];

        var consents = await Service.ListConsentsAsync(Guid.NewGuid(), Cancellation);

        Assert.All(consents, consent => Assert.False(consent.Granted));
        Assert.Equal(3, consents.Count);
    }

    [Fact]
    public async Task A_consent_list_for_a_caller_with_no_person_row_is_a_404_that_names_signup()
    {
        var failure = await Assert.ThrowsAsync<NotFoundException>(
            () => Service.ListConsentsAsync(Guid.NewGuid(), Cancellation));

        Assert.Equal("Person not found — complete signup before accessing consents", failure.Message);
    }

    [Fact]
    public async Task A_consent_write_is_recorded_as_coming_from_the_preference_centre()
    {
        _repository.Appended = new ConsentDecision(ConsentType.OneToOne, true);

        var decision = await Service.UpdateConsentAsync(
            Guid.NewGuid(), ConsentType.OneToOne, granted: true, Cancellation);

        Assert.Equal(new ConsentDecision(ConsentType.OneToOne, true), decision);
        Assert.Equal("preference_center", _repository.AppendedSource);
    }

    [Fact]
    public async Task A_consent_write_for_a_caller_with_no_person_row_is_a_404()
    {
        var failure = await Assert.ThrowsAsync<NotFoundException>(() => Service.UpdateConsentAsync(
            Guid.NewGuid(), ConsentType.OneToOne, granted: true, Cancellation));

        Assert.Equal("Person not found — complete signup before recording consent", failure.Message);
    }
}
