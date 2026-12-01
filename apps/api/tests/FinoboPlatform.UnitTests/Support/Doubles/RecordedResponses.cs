namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Recorded Raadtilbolig traffic, embedded in the test assembly under one folder per endpoint.</summary>
internal static class RecordedResponses
{
    /// <summary>The text of <paramref name="fileName"/> in <paramref name="folder"/>, such as <c>RaadtilboligBolig</c>.</summary>
    internal static string Read(string folder, string fileName)
    {
        var resource = $"{folder}/{fileName}";
        using var stream = typeof(RecordedResponses).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The test assembly does not embed {resource}.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
