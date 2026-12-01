namespace FinoboPlatform.Core.Modules.Loans;

/// <summary>
/// What a refused loan read reaches the client and the operator with. Public because the
/// read raises its failure in <c>Infrastructure</c>, the only layer that can read a SQLSTATE.
/// </summary>
public static class LoanMessages
{
    /// <summary>
    /// 500 from a read the database refused, with the SQLSTATE logged and none of it on the
    /// wire. Never the empty list — see <c>docs/api/modules/loans.md</c>.
    /// </summary>
    public const string ReadFailed = "Failed to fetch loans";
}
