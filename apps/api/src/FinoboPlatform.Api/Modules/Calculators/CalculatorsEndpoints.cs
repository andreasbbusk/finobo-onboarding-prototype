using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Modules.Calculators.Requests;
using FinoboPlatform.Api.Modules.Calculators.Responses;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FinoboPlatform.Api.Modules.Calculators;

/// <summary>The calculator module's HTTP surface: the refinancing calculator for a caller who has an account. See <c>docs/api/modules/calculators.md</c>.</summary>
internal static class CalculatorsEndpoints
{
    /// <summary>Maps the authenticated refinancing calculator route.</summary>
    internal static void MapCalculatorsEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var calculators = app.MapGroup(CalculatorsRoutes.Calculators).WithTags(CalculatorsRoutes.Tag);

        calculators.MapPost(CalculatorsRoutes.RefinancingCalculator, RefinancingCalculatorAsync)
            .WithName(CalculatorsRoutes.RefinancingCalculatorOperation)
            .RequireRateLimiting(RateLimits.RefinancingCalculator.Name)
            .RequireAuth();
    }

    private static async Task<Ok<RefinancingCalculatorResponse>> RefinancingCalculatorAsync(
        RefinancingCalculatorRequest body,
        IAuthContext caller,
        ICalculatorRunner calculators,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(calculators);

        var run = await calculators.RunForCallerAsync(CallerId.Of(caller), body.ToRequest(), cancellationToken);

        return TypedResults.Ok(RefinancingCalculatorResponse.From(run));
    }
}
