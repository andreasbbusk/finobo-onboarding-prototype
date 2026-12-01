namespace FinoboPlatform.UnitTests.Support;

/// <summary>One hand-written C# file under <c>apps/api</c>.</summary>
/// <param name="RelativePath">The path from <c>apps/api</c>, with the platform's separator.</param>
/// <param name="Source">The file's text.</param>
internal sealed record CSharpSource(string RelativePath, string Source);
