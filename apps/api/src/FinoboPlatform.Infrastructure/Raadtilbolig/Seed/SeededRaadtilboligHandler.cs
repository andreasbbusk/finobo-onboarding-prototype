using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Seed;

/// <summary>
/// Raadtilbolig and its Cognito as one socket that answers from <c>homes.json</c>, so the prototype runs without
/// Finobo's credentials. It answers in the provider's own payload shape, so the transport, the mapper and the cache
/// run exactly as they do against the real API. See <c>docs/api/modules/address.md</c>.
/// </summary>
internal sealed class SeededRaadtilboligHandler : HttpMessageHandler
{
    /// <summary>Where the seeded Cognito answers; only the path is matched.</summary>
    internal static readonly Uri TokenUrl = new("https://seeded.invalid/oauth2/token");

    private const string TokenPath = "/oauth2/token";

    private const string AutocompletePrefix = "/" + RaadtilboligOptions.AutocompletePath + "/";

    private const string HousingPrefix = "/" + RaadtilboligOptions.HousingPath + "/";

    // An autocomplete shows a handful of rows, and a short query matches most of the seeded homes.
    private const int MaxSuggestions = 10;

    private static readonly Lazy<JsonObject[]> Homes = new(Load);

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var path = request.RequestUri?.AbsolutePath ?? string.Empty;

        var response = path switch
        {
            TokenPath => Json(new JsonObject { ["access_token"] = "seeded-token", ["expires_in"] = 3600 }),
            _ when path.StartsWith(AutocompletePrefix, StringComparison.Ordinal) => Autocomplete(Segment(path, AutocompletePrefix)),
            _ when path.StartsWith(HousingPrefix, StringComparison.Ordinal) => Housing(Segment(path, HousingPrefix)),
            _ => NotFound(),
        };

        return Task.FromResult(response);
    }

    /// <summary>A row per home whose address contains the typed text, at most ten; none is the provider's 404.</summary>
    private static HttpResponseMessage Autocomplete(string query)
    {
        var typed = Normalised(query);
        var rows = new JsonArray();

        foreach (var home in Homes.Value.Where(home => Normalised(Text(home, "address")).Contains(typed, StringComparison.Ordinal)).Take(MaxSuggestions))
        {
            rows.Add(new JsonObject
            {
                ["query"] = Text(home, "address"),
                ["address"] = new JsonObject
                {
                    ["slug"] = Text(home, "address_slug"),
                    ["property_id"] = home["property_id"]?.DeepClone(),
                },
            });
        }

        return rows.Count > 0 ? Json(rows) : NotFound();
    }

    /// <summary>The home with this slug as a matched <c>v3/bolig</c> answer, its loans on its own property record.</summary>
    private static HttpResponseMessage Housing(string slug)
    {
        if (Homes.Value.FirstOrDefault(home => Text(home, "address_slug") == slug) is not { } home)
        {
            return NotFound();
        }

        var property = (JsonObject)home.DeepClone();
        var loans = property["loans"]?.DeepClone() ?? new JsonArray();
        property.Remove("loans");

        return Json(new JsonObject
        {
            ["address_link_status"] = "matched",
            ["property"] = property,
            ["property_candidates"] = new JsonArray(),
            ["selected_registry_uuid"] = null,
            ["registry_objects"] = new JsonArray
            {
                new JsonObject
                {
                    ["registry_uuid"] = "00000000-0000-4000-8000-000000000001",
                    ["registry_kind"] = "property",
                    ["registrations"] = new JsonArray(),
                    ["loans"] = loans,
                },
            },
        });
    }

    private static string Segment(string path, string prefix) => Uri.UnescapeDataString(path[prefix.Length..]);

    private static string Text(JsonObject home, string key) => home[key]?.GetValue<string>() ?? string.Empty;

    private static string Normalised(string text) =>
        string.Join(' ', text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static HttpResponseMessage Json(JsonNode body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage NotFound() => new(HttpStatusCode.NotFound);

    /// <exception cref="InvalidOperationException">The embedded seed is missing or not a JSON array of objects.</exception>
    private static JsonObject[] Load()
    {
        using var stream = typeof(SeededRaadtilboligHandler).Assembly.GetManifestResourceStream("raadtilbolig-homes.json")
            ?? throw new InvalidOperationException("The embedded raadtilbolig-homes.json is missing.");

        return JsonNode.Parse(stream) is JsonArray homes
            ? [.. homes.Select(home => home as JsonObject ?? throw new InvalidOperationException("Every seeded home must be a JSON object."))]
            : throw new InvalidOperationException("raadtilbolig-homes.json must be a JSON array.");
    }
}
