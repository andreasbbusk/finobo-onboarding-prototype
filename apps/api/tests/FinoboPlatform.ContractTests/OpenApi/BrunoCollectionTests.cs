using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FinoboPlatform.ContractTests.Support;
using Xunit;

namespace FinoboPlatform.ContractTests.OpenApi;

/// <summary>
/// The Bruno collection in <c>apps/api/bruno/</c> and the committed OpenAPI document name the same
/// operations, method and path (<c>docs/conventions/api-bruno-sync.md</c>).
/// </summary>
public sealed partial class BrunoCollectionTests
{
    private const string BaseUrl = "{{baseUrl}}";

    // The stub-endpoint skill sets this summary on every stub and gives a stub no Bruno request.
    private const string StubSummaryPrefix = "Stub:";

    [Fact]
    public void Every_operation_has_a_bruno_request()
    {
        var requests = Requests();
        var operations = Operations();

        // Assert.True below passes when nothing was read, so this guard cannot go green reading nothing.
        Assert.NotEmpty(operations);

        var missing = operations
            .Where(operation => !requests.Any(request => MatchOf(request, operations) == operation))
            .ToList();

        Assert.True(missing.Count == 0, $"No .bru request in apps/api/bruno/ for: {string.Join(", ", missing)}");
    }

    [Fact]
    public void Every_bruno_request_matches_an_operation()
    {
        var operations = Operations();
        var requests = Requests();

        // Assert.Empty below passes over an empty sequence, so this guard cannot go green reading nothing.
        Assert.NotEmpty(requests);

        var orphans = requests
            .Where(request => MatchOf(request, operations) is null)
            .Select(request => $"{request.File}: {request.Method} {request.Url}")
            .ToList();

        Assert.True(orphans.Count == 0, $"No operation in apps/api/openapi.json for: {string.Join(", ", orphans)}");
    }

    /// <summary>
    /// The operation a request calls: the literal path before a templated one, so <c>/person/consents</c>
    /// never stands in for <c>/person/{id}</c>.
    /// </summary>
    private static string? MatchOf((string File, string Method, string Url) request, IReadOnlyList<string> operations)
    {
        if (!request.Url.StartsWith(BaseUrl, StringComparison.Ordinal))
        {
            return null;
        }

        var path = request.Url[BaseUrl.Length..].Split('?')[0];

        return operations
            .Where(operation => operation.StartsWith(request.Method + " ", StringComparison.Ordinal))
            .Where(operation => PathPattern(operation[(request.Method.Length + 1)..]).IsMatch(path))
            .OrderBy(operation => operation.Count(character => character == '{'))
            .FirstOrDefault();
    }

    // A Bruno request fills a path parameter with a sample value, so `{id}` matches any one segment.
    private static Regex PathPattern(string template) =>
        new($"^{TemplateParameter().Replace(Regex.Escape(template), "[^/]+")}$", RegexOptions.CultureInvariant);

    private static List<string> Operations()
    {
        var document = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!.AsObject();

        return
        [
            .. OpenApiOperations.Of(document)
                .Where(operation => operation.Summary?.StartsWith(StubSummaryPrefix, StringComparison.Ordinal) != true)
                .Select(operation => operation.Location),
        ];
    }

    /// <summary>Every request file, as its verb block and <c>url:</c> line.</summary>
    private static List<(string File, string Method, string Url)> Requests()
    {
        var collection = RepositorySources.DirectoryOf(RepositorySources.BrunoManifest);

        return
        [
            .. from file in Directory.EnumerateFiles(collection, "*.bru", SearchOption.AllDirectories)
               let relative = Path.GetRelativePath(collection, file)
               let text = File.ReadAllText(file)
               where text.Contains("type: http", StringComparison.Ordinal)
               let block = VerbBlock().Match(text)
               select block.Success
                   ? (relative, block.Groups["method"].Value.ToUpperInvariant(), block.Groups["url"].Value.Trim())
                   : (relative, "?", "(no verb block with a url: line)")
        ];
    }

    // The verb block opens a line on its own and holds `url:` before its closing brace.
    [GeneratedRegex(@"^(?<method>get|post|put|patch|delete|head|options) \{\r?\n(?:(?!\}).*\r?\n)*?\s*url:(?<url>.*)$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex VerbBlock();

    [GeneratedRegex(@"\\\{[^/]+?}")]
    private static partial Regex TemplateParameter();
}
