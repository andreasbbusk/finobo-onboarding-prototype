using System.Text.Json.Nodes;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Raadtilbolig's recorded variable rate quotes for M1 and their request, embedded in the test assembly.</summary>
internal static class RecordedRateQuotes
{
    private const string Folder = "RaadtilboligRates";
    private const string Name = "rates-variable-m1";

    /// <summary>The recorded response.</summary>
    internal static string Response() => RecordedResponses.Read(Folder, $"{Name}.json");

    /// <summary>The request that produced the response.</summary>
    internal static JsonNode Request() =>
        JsonNode.Parse(RecordedResponses.Read(Folder, $"{Name}.request.json"))
        ?? throw new InvalidOperationException($"The recorded request {Name} is empty.");
}
