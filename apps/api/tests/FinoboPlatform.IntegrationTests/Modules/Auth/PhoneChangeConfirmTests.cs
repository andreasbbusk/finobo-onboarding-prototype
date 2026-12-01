using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Sms;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Auth;

/// <summary>The phone change's confirm step against Postgres.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PhoneChangeConfirmTests(PlatformDatabaseFixture database)
{
    private const string NewPhone = "+4522334455";

    private const string Code = "123456";

    private const string WrongCode = "654321";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Confirm_moves_only_the_callers_row_onto_the_new_number_confirmed_and_deletes_the_flow()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var theirsBefore = await ContactAsync(theirs);
        var flowId = await StartedAsync(mine);

        await ConfirmAsync(mine, flowId, Code);

        var contact = await ContactAsync(mine);
        Assert.Equal((NewPhone, true), (contact.Phone, contact.PhoneConfirmed));
        Assert.Equal(theirsBefore, await ContactAsync(theirs));
        Assert.False(await database.AuthFlowExistsAsync(flowId));
    }

    [Fact]
    public async Task Confirm_refuses_another_accounts_flow_and_charges_nothing()
    {
        var mine = await database.NewPersonAsync(Cancellation);
        var theirs = await database.NewPersonAsync(Cancellation);
        var flowId = await StartedAsync(mine);

        await Assert.ThrowsAsync<BadRequestException>(() => ConfirmAsync(theirs, flowId, Code));

        Assert.Equal(0, (await database.AuthFlowAsync(flowId)).Attempts);
        Assert.Null((await ContactAsync(theirs)).Phone);
        Assert.Null((await ContactAsync(mine)).Phone);
    }

    [Fact]
    public async Task Confirm_refuses_an_expired_flow()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flowId = await StartedAsync(person, DateTimeOffset.UtcNow.AddMinutes(-1));

        await Assert.ThrowsAsync<BadRequestException>(() => ConfirmAsync(person, flowId, Code));

        Assert.Equal(0, (await database.AuthFlowAsync(flowId)).Attempts);
        Assert.Null((await ContactAsync(person)).Phone);
    }

    [Fact]
    public async Task Each_wrong_code_charges_one_attempt_until_the_cap_refuses_the_right_one()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flowId = await StartedAsync(person);

        for (var attempt = 1; attempt <= ContactChangePolicy.MaxAttempts; attempt++)
        {
            await Assert.ThrowsAsync<BadRequestException>(() => ConfirmAsync(person, flowId, WrongCode));
            Assert.Equal(attempt, (await database.AuthFlowAsync(flowId)).Attempts);
        }

        await Assert.ThrowsAsync<BadRequestException>(() => ConfirmAsync(person, flowId, Code));

        Assert.Equal(ContactChangePolicy.MaxAttempts, (await database.AuthFlowAsync(flowId)).Attempts);
        Assert.Null((await ContactAsync(person)).Phone);
    }

    private async Task<Guid> StartedAsync(PlatformPerson person, DateTimeOffset? expiresAt = null)
    {
        var flowId = Guid.NewGuid();
        var pendingChange = new PendingContactChange(
            flowId,
            NewPhone,
            ContactChangeCode.Hash(flowId, Code),
            Attempts: 0,
            expiresAt ?? DateTimeOffset.UtcNow + ContactChangePolicy.CodeTtl);

        await database.InScopeAsync<IPhoneChangeFlowRepository, bool>(
            store => store.StartAsync(person.AuthUserId, pendingChange, Cancellation));

        return flowId;
    }

    private async Task ConfirmAsync(PlatformPerson person, Guid flowId, string code)
    {
        await using var services = database.Scope();
        var phoneChange = new PhoneChange(
            services.ServiceProvider.GetRequiredService<IPhoneChangeFlowRepository>(),
            new UnconfiguredSmsClient(NullLogger<UnconfiguredSmsClient>.Instance),
            services.ServiceProvider.GetRequiredService<IPersonContactLookup>(),
            TimeProvider.System,
            NullLogger<PhoneChange>.Instance);

        await phoneChange.ConfirmAsync(person.AuthUserId, flowId, code, Cancellation);
    }

    private async Task<PersonContact> ContactAsync(PlatformPerson person) =>
        (await database.InScopeAsync<IPersonContactLookup, PersonContact?>(
            people => people.FindContactAsync(person.AuthUserId, Cancellation)))!;
}
