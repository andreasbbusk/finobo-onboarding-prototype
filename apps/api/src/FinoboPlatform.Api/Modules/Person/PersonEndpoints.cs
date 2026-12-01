using System.ComponentModel.DataAnnotations;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Modules.Household.Responses;
using FinoboPlatform.Api.Modules.Person.Requests;
using FinoboPlatform.Api.Modules.Person.Responses;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FinoboPlatform.Api.Modules.Person;

/// <summary>
/// The person module's HTTP surface: the caller's profile, and their consents. See
/// <c>docs/api/modules/person.md</c>.
/// </summary>
internal static class PersonEndpoints
{
    /// <summary>
    /// Maps the profile read, the profile patch, the two consent routes,
    /// <c>PATCH /person/{id}</c> and the two economy reads.
    /// </summary>
    internal static void MapPersonEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var person = app.MapGroup(PersonRoutes.Person)
            .WithTags(PersonRoutes.Tag)
            .RequireAuth();

        person.MapGet(string.Empty, GetPersonAsync).WithName(PersonRoutes.GetPersonOperation);
        person.MapPatch(string.Empty, UpdatePersonAsync).WithName(PersonRoutes.UpdatePersonOperation);
        person.MapGet(PersonRoutes.Consents, GetConsentsAsync).WithName(PersonRoutes.GetConsentsOperation);
        person.MapPut(PersonRoutes.Consent, UpdateConsentAsync).WithName(PersonRoutes.UpdateConsentOperation);
        person.MapPatch(PersonRoutes.HouseholdPerson, UpdateHouseholdPerson).WithName(PersonRoutes.UpdateHouseholdPersonOperation);
        person.MapGet(PersonRoutes.Economy, GetEconomy).WithName(PersonRoutes.GetEconomyOperation);
        person.MapGet(PersonRoutes.EconomyHistory, GetEconomyHistory).WithName(PersonRoutes.GetEconomyHistoryOperation);
    }

    private static async Task<Ok<GetPersonResponse>> GetPersonAsync(
        IAuthContext auth,
        PersonService people,
        CancellationToken cancellationToken)
    {
        var profile = await people.GetPersonAsync(CallerId.Of(auth), cancellationToken);

        return TypedResults.Ok(GetPersonResponse.From(profile));
    }

    private static async Task<Ok<UpdatePersonResponse>> UpdatePersonAsync(
        UpdatePersonRequest body,
        IAuthContext auth,
        PersonService people,
        CancellationToken cancellationToken)
    {
        var profile = await people
            .UpdatePersonAsync(CallerId.Of(auth), body.ToPatch(), cancellationToken);

        return TypedResults.Ok(UpdatePersonResponse.From(profile));
    }

    private static async Task<Ok<GetConsentsResponse>> GetConsentsAsync(
        IAuthContext auth,
        PersonService people,
        CancellationToken cancellationToken)
    {
        var decisions = await people.ListConsentsAsync(CallerId.Of(auth), cancellationToken);

        return TypedResults.Ok(GetConsentsResponse.From(decisions));
    }

    private static async Task<Ok<Consent>> UpdateConsentAsync(
        // An annotated string and not the ConsentType enum: route binding is
        // Enum.TryParse over member names, so bound as the enum this route refuses
        // `marketing_information` and accepts `MarketingInformation`, which the
        // contract does not contain. The document publishes the same three values
        // either way, so nothing fails if this is "tidied" into the enum.
        [AllowedValues(
            ConsentTypes.MarketingInformation,
            ConsentTypes.CustomerServiceCommunication,
            ConsentTypes.OneToOne)]
        string type,
        UpdateConsentRequest body,
        IAuthContext auth,
        PersonService people,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        var decision = await people
            .UpdateConsentAsync(CallerId.Of(auth), ConsentTypes.Parse(type), body.Granted, cancellationToken);

        return TypedResults.Ok(Consent.From(decision));
    }

    private static async Task<Ok<GetHouseholdResponse>> UpdateHouseholdPerson(
        Guid id,
        UpdateHouseholdPersonRequest body,
        IAuthContext auth,
        IHouseholdService household,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        var snapshot = await household.PatchPersonAsync(CallerId.Of(auth), id, body.ToPatch(), cancellationToken);

        return TypedResults.Ok(GetHouseholdResponse.From(snapshot));
    }

    private static async Task<Ok<EconomyResponse>> GetEconomy(
        Guid id,
        IAuthContext auth,
        IHouseholdService household,
        CancellationToken cancellationToken)
    {
        var income = await household.GetMemberIncomeAsync(CallerId.Of(auth), id, cancellationToken);

        return TypedResults.Ok(EconomyResponse.From(income));
    }

    private static async Task<Ok<EconomyHistoryResponse>> GetEconomyHistory(
        Guid id,
        IAuthContext auth,
        IHouseholdService household,
        CancellationToken cancellationToken)
    {
        var history = await household.GetMemberIncomeHistoryAsync(CallerId.Of(auth), id, cancellationToken);

        return TypedResults.Ok(EconomyHistoryResponse.From(history));
    }
}
