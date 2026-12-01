using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Email;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Auth;

/// <summary>The email change under concurrent presentations of one code, against Postgres.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class EmailChangeAttemptCapTests(PlatformDatabaseFixture database)
{
    private const int Guesses = 20;

    private const string Code = "123456";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The comparison is local, so every charge that lands is one guess compared.
    [Fact]
    public async Task Concurrent_wrong_codes_are_compared_no_more_often_than_the_cap()
    {
        var (accountId, flowId) = await StartedAsync();

        var refusals = await PresentConcurrentlyAsync(accountId, flowId, "000000");

        Assert.All(refusals, refusal => Assert.IsType<BadRequestException>(refusal));
        Assert.Equal(ContactChangePolicy.MaxAttempts, await AttemptsAsync(flowId));
    }

    // The stand-in mail client refuses every send, so the one advance shows as the one 502.
    [Fact]
    public async Task Concurrent_correct_codes_advance_the_flow_once()
    {
        var (accountId, flowId) = await StartedAsync();

        var refusals = await PresentConcurrentlyAsync(accountId, flowId, Code);

        Assert.Single(refusals, refusal => refusal is BadGatewayException);
        Assert.All(
            refusals.Where(refusal => refusal is not BadGatewayException),
            refusal => Assert.IsType<BadRequestException>(refusal));
        Assert.Equal("email_change", (await database.AuthFlowAsync(flowId)).Kind);
    }

    private async Task<(Guid AccountId, Guid FlowId)> StartedAsync()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var flowId = Guid.NewGuid();
        var pendingChange = new PendingContactChange(
            flowId,
            "ny.adresse@finobo.dk",
            ContactChangeCode.Hash(flowId, Code),
            Attempts: 0,
            DateTimeOffset.UtcNow + ContactChangePolicy.CodeTtl);

        await using var services = database.Scope();
        await services.ServiceProvider.GetRequiredService<IEmailChangeFlowRepository>()
            .StartAsync(person.AuthUserId, pendingChange, Cancellation);

        return (person.AuthUserId, flowId);
    }

    private Task<Exception?[]> PresentConcurrentlyAsync(Guid accountId, Guid flowId, string code) =>
        Task.WhenAll(Enumerable.Range(0, Guesses).Select(async _ =>
        {
            await using var services = database.Scope();
            var change = ChangeOver(services.ServiceProvider);

            return await Record.ExceptionAsync(
                () => change.ConfirmCurrentAsync(accountId, flowId, code, Cancellation));
        }));

    private static EmailChange ChangeOver(IServiceProvider services) =>
        new(
            services.GetRequiredService<IEmailChangeFlowRepository>(),
            new UnconfiguredEmailClient(NullLogger<UnconfiguredEmailClient>.Instance),
            services.GetRequiredService<IPersonContactLookup>(),
            services.GetRequiredService<IPersonContactMirror>(),
            new UnreachableIdentityProvider(),
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            TimeProvider.System,
            NullLogger<EmailChange>.Instance);

    private async Task<int> AttemptsAsync(Guid flowId) => (await database.AuthFlowAsync(flowId)).Attempts;
}
