using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using FinoboPlatform.UnitTests.Support.Examples;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Calculators;

/// <summary>
/// The signed-in run through the host's own composition: the case the caller sent is what is calculated and
/// stored for their person, whatever their stored valuation says.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class CalculatorsServiceTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The subject's seeded valuation is 3,100,000 from an AVM in 8000, so each audited field tells the two apart.
    [Fact]
    public async Task A_signed_in_run_audits_the_value_its_source_and_the_postcode_the_caller_sent()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var run = await RunForCallerAsync(subject.AuthUserId);

        Assert.True(run.Persisted);
        Assert.Equal(
            (4_000_000m, 5000, "public_valuation"),
            await database.NewestPropertyInputAsync(subject.PersonId, CalculatorKeys.Refinancing, Cancellation));
    }

    [Fact]
    public async Task A_signed_in_run_stores_its_audit_and_figures()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        await RunForCallerAsync(subject.AuthUserId);

        Assert.Equal(new StoredRun(HasAudit: true, HasFigures: true), await NewestLoanRunOfAsync(subject.PersonId));
    }

    [Fact]
    public async Task A_caller_with_no_person_row_is_a_404()
    {
        var refusal = await Assert.ThrowsAsync<NotFoundException>(() => RunForCallerAsync(Guid.NewGuid()));

        Assert.Equal(AuthMessages.PersonNotFound, refusal.Message);
    }

    private async Task<RefinancingCalculatorRun> RunForCallerAsync(Guid authUserId)
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        await using var scope = host.Services.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<ICalculatorRunner>()
            .RunForCallerAsync(authUserId, SpecExample.One.Request(), Cancellation);
    }

    private Task<StoredRun> NewestLoanRunOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().CalculatorRuns
            .AsNoTracking()
            .Where(run => run.PersonId == personId && run.CalculatorKey == CalculatorKeys.Refinancing)
            .OrderByDescending(run => run.CreatedAt)
            .Select(run => new StoredRun(
                run.CalculatorAudit != null,
                run.CalculatorResultRefinancing != null))
            .FirstAsync(Cancellation));

    /// <summary>A run and what hangs off it, read as one.</summary>
    private sealed record StoredRun(bool HasAudit, bool HasFigures);
}
