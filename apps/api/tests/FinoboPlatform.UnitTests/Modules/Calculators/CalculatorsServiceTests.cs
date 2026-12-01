using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Calculators;

/// <summary>
/// The calculator service's two entry points and its failure policy, over the real Director. The signed-in
/// entry calculates the case it is handed; a refused persist is absorbed on either entry.
/// </summary>
public sealed class CalculatorsServiceTests
{
    /// <summary>
    /// A refusal with no <c>details</c>: <see cref="CalculatorRunFailure"/> has no field for one, so
    /// row values cannot travel with an absorbed failure.
    /// </summary>
    private static readonly CalculatorRunFailure Refusal = new(
        "23505",
        "duplicate key value violates unique constraint \"calculator_result_refinancing_pkey\"",
        Hint: null);

    private static readonly Guid PersonId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");

    private static readonly Guid AuthUserId = Guid.Parse("6f1b0f24-6b8a-4a54-9f2c-1d0b6d9a4c11");

    private static readonly Guid[] LoanIds =
    [
        Guid.Parse("00000000-0000-4000-8000-0000000000b1"),
        Guid.Parse("00000000-0000-4000-8000-0000000000b2"),
        Guid.Parse("00000000-0000-4000-8000-0000000000b3"),
    ];

    // The spec's example 1, so the service is checked end to end against its figures.
    private static readonly CalculatorProperty ExampleOneProperty =
        new(new CalculatorValuation(4_000_000m, ValueSource.PublicValuation), 5000);

    private static readonly OnboardingLoan[] ExampleOneSubmitted =
    [
        new(LoanIds[0], "realkredit", 1_800_000m, 5m, 25, "fast", "afdrag", null, null, null, null),
        new(LoanIds[1], "realkredit", 400_000m, 4.2m, 20, "variabel", "afdragsfri", null, null, null, null),
        new(LoanIds[2], "banklaan", 250_000m, 7.5m, 10, "variabel", "afdrag", null, null, null, null),
    ];

    private readonly ScriptedCalculatorRepository _calculatorRepository = new();

    private readonly ScriptedMarketAssumptionsSource _market = new(SpecExample.Market);

    private readonly RecordingIssueReporter _issues = new();

    private CalculatorsService Service =>
        new(new RefinancingDirector(_market, TestZones.Approved), _calculatorRepository, _issues);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_run_for_a_person_is_persisted_under_onboarding_and_answers_example_1s_figures()
    {
        var run = await RunForPersonAsync(ExampleOneProperty);

        var persisted = Assert.Single(_calculatorRepository.Persisted);
        Assert.Equal((PersonId, CalculatorKeys.Onboarding), (persisted.PersonId, persisted.CalculatorKey));
        Assert.Equal(LoanIds, persisted.Run.LoanIds);
        Assert.Equal(SpecExampleFigures.One, run?.Figures);
        Assert.True(run?.Persisted);

        // Paired with the capture below: nothing is reported when nothing failed, so
        // the assertion there is about the failure rather than about a live reporter.
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_calculation_handed_over_is_stored_under_onboarding_without_asking_the_market_again()
    {
        var director = new RefinancingDirector(_market, TestZones.Approved);
        var calculation = (await director.CalculateAsync(SpecExample.One.Request(), Cancellation)).RequireCalculated();

        var run = await Service.StoreForPersonAsync(PersonId, ExampleOneSubmitted, calculation, Cancellation);

        var persistedRun = Assert.Single(_calculatorRepository.Persisted);
        Assert.Equal(1, _market.Calls);
        Assert.Equal((PersonId, CalculatorKeys.Onboarding), (persistedRun.PersonId, persistedRun.CalculatorKey));
        Assert.Equal(LoanIds, persistedRun.Run.LoanIds);
        Assert.Same(calculation, persistedRun.Run.Calculation);
        Assert.Equal((SpecExampleFigures.One, true), (run.Figures, run.Persisted));
    }

    [Fact]
    public async Task A_person_case_with_no_estimated_value_is_skipped_and_stores_nothing()
    {
        var run = await RunForPersonAsync(ExampleOneProperty with { Valuation = null });

        Assert.Null(run);
        Assert.Empty(_calculatorRepository.Persisted);
    }

    [Fact]
    public async Task A_signed_in_case_is_stored_for_the_callers_person_under_the_loan_key_with_no_loan_ids()
    {
        var run = await Service.RunForCallerAsync(AuthUserId, SpecExample.One.Request(), Cancellation);

        Assert.Equal([AuthUserId], _calculatorRepository.LookedUp);
        var persisted = Assert.Single(_calculatorRepository.Persisted);
        Assert.Equal((PersonId, CalculatorKeys.Refinancing), (persisted.PersonId, persisted.CalculatorKey));
        Assert.Empty(persisted.Run.LoanIds);
        Assert.Equal(SpecExample.One.Property, persisted.Run.Calculation.Property);
        Assert.Equal((SpecExampleFigures.One, SpecExample.OneLoanCounts, true), (run.Figures, run.LoanCounts, run.Persisted));
    }

    // The route's validation admits only what the engine takes, so a refusal here means the two have drifted apart.
    [Fact]
    public async Task A_signed_in_case_the_engine_refuses_is_a_defect_and_nothing_is_stored()
    {
        var unvalued = SpecExample.One.Request() with { Property = ExampleOneProperty with { Valuation = null } };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Service.RunForCallerAsync(AuthUserId, unvalued, Cancellation));

        Assert.Empty(_calculatorRepository.Persisted);
    }

    [Fact]
    public async Task A_signed_in_caller_with_no_person_row_is_a_404_before_the_market_is_asked()
    {
        _calculatorRepository.PersonId = null;

        var failure = await Assert.ThrowsAsync<NotFoundException>(
            () => Service.RunForCallerAsync(AuthUserId, SpecExample.One.Request(), Cancellation));

        Assert.Equal(AuthMessages.PersonNotFound, failure.Message);
        Assert.Equal(0, _market.Calls);
        Assert.Empty(_calculatorRepository.Persisted);
    }

    [Fact]
    public async Task A_refused_person_lookup_abandons_the_signed_in_run_before_anything_is_calculated()
    {
        _calculatorRepository.PersonFailure = new InternalErrorException(AuthMessages.PersonLookupFailed);

        await Assert.ThrowsAsync<InternalErrorException>(
            () => Service.RunForCallerAsync(AuthUserId, SpecExample.One.Request(), Cancellation));

        Assert.Equal(0, _market.Calls);
        Assert.Empty(_calculatorRepository.Persisted);
    }

    [Fact]
    public async Task A_refused_persist_still_delivers_the_figures_and_raises_an_issue()
    {
        _calculatorRepository.Outcome = new CalculatorRunOutcome(Refusal);

        var run = await RunForPersonAsync(ExampleOneProperty);

        Assert.False(run?.Persisted);
        Assert.Equal(SpecExampleFigures.One, run?.Figures);

        var captured = Assert.Single(_issues.Captured);
        Assert.True(captured.IsError);
        Assert.Equal(CalculatorMessages.PersistFailed, captured.Message);
        Assert.Equal(Refusal.ErrorCode, captured.Context?["errorCode"]);
    }

    [Fact]
    public async Task A_refused_persist_of_a_signed_in_run_still_delivers_the_figures()
    {
        _calculatorRepository.Outcome = new CalculatorRunOutcome(Refusal);

        var run = await Service.RunForCallerAsync(AuthUserId, SpecExample.One.Request(), Cancellation);

        Assert.Equal((SpecExampleFigures.One, false), (run.Figures, run.Persisted));
        Assert.Single(_issues.Captured);
    }

    [Fact]
    public async Task A_refused_persist_reports_the_three_whitelisted_fields_and_nothing_else()
    {
        _calculatorRepository.Outcome = new CalculatorRunOutcome(Refusal);

        await RunForPersonAsync(ExampleOneProperty);

        // The exact key set, because an absence check passes a payload spelling the details as detail,
        // row or failingRow; asserting all three keys present stops an empty context passing.
        var context = Assert.Single(_issues.Captured).Context;
        Assert.NotNull(context);
        Assert.Equal(["errorCode", "dbMessage", "hint"], [.. context.Keys]);
        Assert.Equal(Refusal.Message, context["dbMessage"]);
        Assert.Null(context["hint"]);
    }

    private Task<RefinancingCalculatorRun?> RunForPersonAsync(CalculatorProperty property) =>
        Service.RunForPersonAsync(PersonId, property, ExampleOneSubmitted, Cancellation);
}
