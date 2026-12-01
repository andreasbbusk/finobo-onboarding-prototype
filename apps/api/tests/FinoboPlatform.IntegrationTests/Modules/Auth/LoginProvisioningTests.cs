using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Infrastructure.Telemetry.PostHog;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Auth;

/// <summary>A first sign-in against Postgres: the person row exists only for an address the policy accepts.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class LoginProvisioningTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PlusAddressMode.RefuseAll, "kunde+test@finobo.dk")]
    [InlineData(PlusAddressMode.RefuseAll, "kunde+test@gmail.com")]
    [InlineData(PlusAddressMode.FinoboDomainOnly, "kunde+test@gmail.com")]
    [InlineData(PlusAddressMode.FinoboDomainOnly, "kunde+test@beta.finobo.dk")]
    public async Task A_refused_first_sign_in_writes_no_person_row(PlusAddressMode mode, string address)
    {
        var accountId = Guid.NewGuid();

        await Assert.ThrowsAsync<BadRequestException>(() => LogInAsync(mode, accountId, address));

        Assert.Equal(0, await RowsForAsync(accountId));
    }

    // Proves the read above can see a row this path writes. Each address differs:
    // the suite shares one database, and person_email_unique_idx folds case.
    [Theory]
    [InlineData(PlusAddressMode.RefuseAll, "kunde@finobo.dk")]
    [InlineData(PlusAddressMode.FinoboDomainOnly, "kunde+test@finobo.dk")]
    [InlineData(PlusAddressMode.FinoboDomainOnly, "kunde+cased@FINOBO.DK")]
    public async Task An_accepted_first_sign_in_writes_the_person_row(PlusAddressMode mode, string address)
    {
        var accountId = Guid.NewGuid();

        await LogInAsync(mode, accountId, address);

        Assert.Equal(1, await RowsForAsync(accountId));
    }

    private async Task<Authentication> LogInAsync(PlusAddressMode mode, Guid accountId, string address)
    {
        await using var services = database.Scope();
        var unreachable = new UnreachableIdentityProvider();
        var auth = new AuthService(
            new IssuingIdentityProvider(accountId, address),
            unreachable,
            services.ServiceProvider.GetRequiredService<IPersonProvisioner>(),
            unreachable,
            new PlusAddressPolicy(mode),
            new NullAnalyticsClient(),
            TimeProvider.System,
            NullLogger<AuthService>.Instance);

        return await auth.LogInAsync(address, "a-password", Cancellation);
    }

    private Task<int> RowsForAsync(Guid accountId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .CountAsync(person => person.AuthUserId == accountId, Cancellation));
}
