namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <param name="Level">Which of the two methods was called.</param>
/// <param name="Message">The issue's title.</param>
/// <param name="Context">What travelled with it.</param>
internal sealed record CapturedIssue(
    IssueLevel Level,
    string Message,
    IReadOnlyDictionary<string, object?>? Context);
