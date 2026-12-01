using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Rpc;

/// <summary>
/// The calculator module's single Postgres function.
/// See <c>docs/api/reference/postgres-functions.md</c>.
/// </summary>
public sealed class CalculatorRpc(PlatformDbContext context)
{
    /// <summary>
    /// <c>platform.create_calculator_run</c> — writes the run, its audit and its figures in one transaction.
    /// <c>service_role</c> only; authorization happened upstream.
    /// </summary>
    /// <returns>The run id.</returns>
    public Task<Guid> CreateCalculatorRun(
        Guid personId,
        string calculatorKey,
        CalculatorRunWrite run,
        CancellationToken cancellationToken) =>
        context.Database
            .SqlQueryRaw<Guid>(
                """
                select platform.create_calculator_run(
                  p_person_id      => @person_id,
                  p_calculator_key => @calculator_key,
                  p_input          => @input,
                  p_output         => @output,
                  p_refinancing    => @refinancing
                ) as "Value"
                """,
                RpcParameter.Uuid("person_id", personId),
                RpcParameter.Text("calculator_key", calculatorKey),
                RpcParameter.Jsonb("input", run.InputJson),
                RpcParameter.Jsonb("output", run.OutputJson),
                RpcParameter.Jsonb("refinancing", run.RefinancingJson))
            .SingleAsync(cancellationToken);
}
