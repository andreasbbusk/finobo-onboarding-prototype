using System.Net;
using System.Text;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using HouseholdInviteEntity = FinoboPlatform.Infrastructure.Persistence.Entities.HouseholdInvite;

namespace FinoboPlatform.IntegrationTests.Modules.Household;

/// <summary>
/// Accept is Authenticated only: a signup invitee with no confirmed phone still gets 204, not 403.
/// The accept logic is <c>HouseholdInviteAcceptTests</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdInviteAcceptGuardTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accepting_with_no_confirmed_phone_is_204_not_403()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);

        var inviterHouseholdId = await ProvisionAsync(host, inviter.PersonId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, invitee.PersonId);
        var accessToken = await SessionAsync(invitee.AuthUserId);

        var request = Authenticated(HttpMethod.Post, "/household/invite/accept", accessToken);
        request.Content = new StringContent($$"""{"token":"{{rawToken}}"}""", Encoding.UTF8, "application/json");

        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<Guid> ProvisionAsync(LiveOnboardingHost host, Guid personId)
    {
        await using var scope = host.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .CreateAsync(personId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);
    }

    private async Task<string> SeedInviteAsync(Guid householdId, Guid invitedByPersonId, Guid invitedPersonId)
    {
        var rawToken = ServiceTokenSecret.Generate();
        var now = DateTime.UtcNow;

        await database.AddAsServiceRole(
            context => context.HouseholdInvites.Add(new HouseholdInviteEntity
            {
                Id = Guid.NewGuid(),
                HouseholdId = householdId,
                InvitedByPersonId = invitedByPersonId,
                InvitedPersonId = invitedPersonId,
                TokenHash = ServiceTokenSecret.Hash(rawToken),
                CreatedAt = now,
                ExpiresAt = now.AddDays(1),
                MailedAt = now,
            }),
            Cancellation);

        return rawToken;
    }

    /// <summary>A harness-tenant token for an account with no confirmed phone — email-only signup, same as <see cref="PlatformDatabaseFixture.NewPersonAsync"/>.</summary>
    private async Task<string> SessionAsync(Guid authUserId)
    {
        var email = await database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.AuthUserId == authUserId)
            .Select(person => person.Email!)
            .SingleAsync(Cancellation));

        return HarnessTenant.TokenFor(authUserId, email);
    }

    private static HttpRequestMessage Authenticated(HttpMethod method, string path, string accessToken)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");

        return request;
    }
}
