namespace FinoboPlatform.Core.Email;

/// <summary>A template filled in, ready to send.</summary>
/// <param name="Subject">Plain text, entities already decoded.</param>
/// <param name="Html">The body with every value HTML-encoded.</param>
public sealed record RenderedEmail(string Subject, string Html);
