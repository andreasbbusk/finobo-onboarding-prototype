using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary><c>platform.bank</c> against real Postgres: a refresh replaces the whole list, or nothing.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class BankRepositoryTests(PlatformDatabaseFixture database)
{
    private static readonly DateTimeOffset FirstRefresh = new(2026, 11, 2, 4, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset SecondRefresh = new(2026, 11, 3, 4, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_replace_leaves_only_the_new_banks_with_their_values_and_refresh_time()
    {
        await ReplaceAsync([new BankOption("Danske Bank", "Danske Bank"), new BankOption("Sydbank", "Sydbank")], FirstRefresh);

        await ReplaceAsync(
            [new BankOption("Danske Bank", "Danske Bank"), new BankOption("SJF Bank", "Sparekassen Sjælland-Fyn")],
            SecondRefresh);

        var stored = await database.InScopeAsync<IBankRepository, StoredBanks>(banks => banks.ReadAsync(Cancellation));
        Assert.Equal(
            [new BankOption("Danske Bank", "Danske Bank"), new BankOption("SJF Bank", "Sparekassen Sjælland-Fyn")],
            stored.Banks.OrderBy(bank => bank.Name, StringComparer.Ordinal));
        Assert.Equal(SecondRefresh, stored.RefreshedAt);
    }

    [Fact]
    public async Task A_replace_the_database_refuses_keeps_the_banks_already_stored()
    {
        await ReplaceAsync([new BankOption("Danske Bank", "Danske Bank")], FirstRefresh);

        // Refused by the not-null constraint after the delete has run, in the same transaction.
        await Assert.ThrowsAsync<InternalErrorException>(() => ReplaceAsync(
            [new BankOption("Nordea Bank", "Nordea Bank"), new BankOption("Sydbank", null!)],
            SecondRefresh));

        var stored = await database.InScopeAsync<IBankRepository, StoredBanks>(banks => banks.ReadAsync(Cancellation));
        Assert.Equal(["Danske Bank"], stored.Banks.Select(bank => bank.Name));
        Assert.Equal(FirstRefresh, stored.RefreshedAt);
    }

    [Fact]
    public async Task A_replace_meeting_one_in_flight_waits_for_it_and_writes_last()
    {
        await ReplaceAsync([new BankOption("Danske Bank", "Danske Bank")], FirstRefresh);
        var second = Task.CompletedTask;

        // An uncommitted replace, as a refresh on the other revision holds during a deploy.
        await database.RunAsServiceRole(async services =>
        {
            var context = services.Context();
            await context.Banks.ExecuteDeleteAsync(Cancellation);
            context.Banks.Add(new Bank { Name = "Danske Bank", HubspotValue = "Danske Bank", UpdatedAt = FirstRefresh.UtcDateTime });
            await context.SaveChangesAsync(Cancellation);

            second = ReplaceAsync([new BankOption("Danske Bank", "Danske Bank"), new BankOption("Nordea Bank", "Nordea Bank")], SecondRefresh);
            await UntilWaitingAsync(context, second);
        });

        await second;

        var stored = await database.InScopeAsync<IBankRepository, StoredBanks>(banks => banks.ReadAsync(Cancellation));
        Assert.Equal(["Danske Bank", "Nordea Bank"], stored.Banks.Select(bank => bank.Name).Order(StringComparer.Ordinal));
        Assert.Equal(SecondRefresh, stored.RefreshedAt);
    }

    // Commits only once the other replace waits on a lock, so the two overlap rather than run in turn.
    private static async Task UntilWaitingAsync(PlatformDbContext context, Task replace)
    {
        while (!replace.IsCompleted && !await context.Database
            .SqlQuery<bool>($"""select exists (select 1 from pg_locks where not granted) as "Value" """)
            .SingleAsync(Cancellation))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), Cancellation);
        }
    }

    private Task ReplaceAsync(IReadOnlyList<BankOption> banks, DateTimeOffset refreshedAt) =>
        database.InScopeAsync<IBankRepository>(repository => repository.ReplaceAsync(banks, refreshedAt, Cancellation));
}
