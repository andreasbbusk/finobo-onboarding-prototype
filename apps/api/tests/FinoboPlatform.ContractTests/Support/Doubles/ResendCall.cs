namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>One request as Resend would have received it.</summary>
internal sealed record ResendCall(
    HttpMethod Method,
    Uri? Uri,
    string? Authorization,
    string? IdempotencyKey,
    string? Body);
