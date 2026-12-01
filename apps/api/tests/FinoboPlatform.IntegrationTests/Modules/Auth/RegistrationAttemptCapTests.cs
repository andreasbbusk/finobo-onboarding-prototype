using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Infrastructure.Telemetry.PostHog;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Sentry.Extensibility;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Auth;

/// <summary>The registration's wrong-code cap under concurrent guesses, against Postgres.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class RegistrationAttemptCapTests(PlatformDatabaseFixture database)
{
    private const int Guesses = 20;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concurrent_wrong_codes_reach_the_tenant_no_more_often_than_the_cap()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flow = new PendingSignUp(
            Guid.NewGuid(),
            SignUpFlowKind.SignUp,
            person.PersonId,
            person.Email!,
            "a-continuation-handle",
            Attempts: 0,
            DateTimeOffset.UtcNow + SignUpPolicy.FlowTtl);

        await using (var services = database.Scope())
        {
            await services.ServiceProvider.GetRequiredService<ISignUpFlowRepository>().StartAsync(flow, Cancellation);
        }

        var tenant = new WrongCodeRegistration(Guesses, TimeSpan.FromSeconds(2));

        await Task.WhenAll(Enumerable.Range(0, Guesses).Select(_ => GuessAsync(tenant, flow.Id)));

        Assert.Equal(SignUpPolicy.MaxAttempts, tenant.Presented);
        Assert.Equal(SignUpPolicy.MaxAttempts, await AttemptsAsync(flow.Id));
    }

    private async Task GuessAsync(WrongCodeRegistration tenant, Guid flowId)
    {
        await using var services = database.Scope();
        var registration = RegistrationOver(services.ServiceProvider, tenant);

        await Assert.ThrowsAsync<BadRequestException>(
            () => registration.ConfirmAsync(flowId, "000000", Cancellation));
    }

    private static Registration RegistrationOver(IServiceProvider services, WrongCodeRegistration tenant) =>
        new(
            services.GetRequiredService<ISignUpFlowRepository>(),
            tenant,
            new UnreachableIdentityProvider(),
            services.GetRequiredService<IPersonProvisioner>(),
            new UnusedHousehold(),
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            services.GetRequiredService<IInviteeRepository>(),
            new NullAnalyticsClient(),
            new SentryIssueReporter(DisabledHub.Instance),
            TimeProvider.System,
            NullLogger<Registration>.Instance);

    private Task<int> AttemptsAsync(Guid flowId) =>
        database.QueryAsServiceRole(services => services.Context().AuthFlows
            .AsNoTracking()
            .Where(row => row.Id == flowId)
            .Select(row => row.Attempts)
            .SingleAsync(Cancellation));

    /// <summary>Confirm never creates a household, and this scope has no household service.</summary>
    private sealed class UnusedHousehold : IHouseholdService
    {
        private const string Unused = "Confirm does not create a household.";

        public Task<Guid> CreateHouseholdAsync(
            Guid personId,
            int adults,
            int children,
            HouseholdEconomy economy,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);

        public Task<Guid> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);

        public Task<HouseholdSnapshot> GetHouseholdAsync(Guid authUserId, CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);

        public Task<HouseholdSnapshot> LinkPersonAsync(
            Guid authUserId,
            HouseholdMember member,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);

        public Task<HouseholdSnapshot> PatchPersonAsync(
            Guid authUserId,
            Guid personId,
            HouseholdPersonPatch person,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);

        public Task<HouseholdSnapshot> UnlinkPersonAsync(
            Guid authUserId,
            Guid personId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);

        public Task<CurrentIncome> GetMemberIncomeAsync(
            Guid authUserId,
            Guid personId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);

        public Task<EconomySnapshot> GetMemberIncomeHistoryAsync(
            Guid authUserId,
            Guid personId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);

        public Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken) =>
            throw new NotSupportedException(Unused);
    }
}
