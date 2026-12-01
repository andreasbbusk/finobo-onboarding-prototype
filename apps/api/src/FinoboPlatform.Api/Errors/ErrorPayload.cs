namespace FinoboPlatform.Api.Errors;

/// <summary>The envelope's single top-level member.</summary>
internal sealed record ErrorPayload(ErrorBody Error);
