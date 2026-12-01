namespace FinoboPlatform.Core.Modules.Loans;

/// <summary>A variable mortgage's F-number or product, as the wire and <c>platform.loan</c> spell it.</summary>
public static class LoanVariableSubtypes
{
    public const string F1 = "F1";
    public const string F2 = "F2";
    public const string F3 = "F3";
    public const string F4 = "F4";
    public const string F5 = "F5";
    public const string F10 = "F10";
    public const string FKort = "F_KORT";
    public const string RenteMax = "RENTE_MAX";
    public const string FlexT = "FLEX_T";
    public const string FlexLife = "FLEX_LIFE";

    /// <summary>A product the list does not name; the caller's own words say which.</summary>
    public const string Other = "OTHER";
}
