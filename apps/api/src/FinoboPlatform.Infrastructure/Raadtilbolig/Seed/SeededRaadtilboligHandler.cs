using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Seed;

/// <summary>
/// Raadtilbolig and its Cognito as one socket backed by the local snapshot and demo homes. It answers in the
/// provider's own payload shape, so the transport, the mapper and the cache
/// run exactly as they do against the real API. See <c>docs/api/modules/address.md</c>.
/// </summary>
internal sealed class SeededRaadtilboligHandler(SnapshotAddressCatalog? catalog = null) : HttpMessageHandler
{
    /// <summary>Where the seeded Cognito answers; only the path is matched.</summary>
    internal static readonly Uri TokenUrl = new("https://seeded.invalid/oauth2/token");

    private const string TokenPath = "/oauth2/token";

    private const string AutocompletePrefix = "/" + RaadtilboligOptions.AutocompletePath + "/";

    private const string HousingPrefix = "/" + RaadtilboligOptions.HousingPath + "/";

    // An autocomplete shows a handful of rows, and a short query matches most of the seeded homes.
    private const int MaxSuggestions = 10;

    private static readonly Lazy<HomeIndex> Homes = new(Load);

    internal static void LoadSeed() => _ = Homes.Value;

    private sealed record HomeIndex(
        SearchRow[] Rows,
        Dictionary<string, PropertyLocation> BySlug,
        Dictionary<ulong, List<int>> ByTrigram,
        long PropertiesStart);

    private readonly record struct SearchRow(string Address, string NormalisedAddress, string Slug, int PropertyId);

    private readonly record struct PropertyLocation(int BlockOffset, int Offset, int Length);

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
    private HttpResponseMessage Autocomplete(string query)
    {
        var rows = new JsonArray();
        if (catalog is not null)
        {
            foreach (var address in catalog.Search(query, MaxSuggestions))
            {
                rows.Add(Suggestion(address.Label, address.Slug, propertyId: null));
            }

            return rows.Count > 0 ? Json(rows) : NotFound();
        }

        var typed = Normalised(query);
        var homes = Homes.Value;
        foreach (var index in Candidates(homes, typed))
        {
            var home = homes.Rows[index];
            if (!home.NormalisedAddress.Contains(typed, StringComparison.Ordinal))
            {
                continue;
            }

            rows.Add(Suggestion(home.Address, home.Slug, home.PropertyId));

            if (rows.Count == MaxSuggestions)
            {
                break;
            }
        }

        return rows.Count > 0 ? Json(rows) : NotFound();
    }

    private static JsonObject Suggestion(string label, string slug, int? propertyId) =>
        new()
        {
            ["query"] = label,
            ["address"] = new JsonObject { ["slug"] = slug, ["property_id"] = propertyId },
        };

    private static IEnumerable<int> Candidates(HomeIndex homes, string query)
    {
        List<int>? fewest = null;
        for (var i = 0; i + 2 < query.Length; i++)
        {
            if (!homes.ByTrigram.TryGetValue(Trigram(query, i), out var matches))
            {
                return [];
            }

            if (fewest is null || matches.Count < fewest.Count)
            {
                fewest = matches;
            }
        }

        return fewest ?? Enumerable.Range(0, homes.Rows.Length);
    }

    private static ulong Trigram(string text, int offset) =>
        ((ulong)text[offset] << 32) | ((ulong)text[offset + 1] << 16) | text[offset + 2];

    /// <summary>The home with this slug as a matched <c>v3/bolig</c> answer, its loans on its own property record.</summary>
    private HttpResponseMessage Housing(string slug)
    {
        JsonObject property;
        if (catalog is not null && slug.StartsWith("dar-", StringComparison.Ordinal))
        {
            if (catalog.Find(slug) is not { } address)
            {
                return NotFound();
            }

            property = SnapshotProperty(slug, address);
        }
        else
        {
            var homes = Homes.Value;
            if (!homes.BySlug.TryGetValue(slug, out var location))
            {
                return NotFound();
            }

            property = ReadProperty(homes.PropertiesStart, location);
        }

        var loans = property["loans"] ?? new JsonArray();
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

    private static JsonObject SnapshotProperty(string slug, SnapshotAddressCatalog.Property address)
    {
        var property = new JsonObject
        {
            ["address"] = address.Label,
            ["address_slug"] = slug,
            ["property_type"] = address.Type,
            ["weighted_area"] = address.Area,
            ["building_construction_year"] = address.ConstructionYear,
        };

        if (!address.Rented && address.Area is { } area && address.PricePerSquareMetre is { } price)
        {
            var value = decimal.Round(area * (decimal)price / 10_000m, 0, MidpointRounding.AwayFromZero) * 10_000m;
            property["predicted_total_purchase_sum"] = value;
            // A rounded demo balance against the area-based valuation, with fixed example terms.
            var balance = decimal.Floor(value * 0.60m / 1000m) * 1000m;
            if (balance > 0)
            {
                property["loans"] = new JsonArray(new JsonObject
                {
                    ["loan_type"] = "Realkredit lån",
                    ["principal_balance"] = balance,
                    // Nationalbank DNRNURI, households, DKK, fixation over 10 years, October 2026. Already includes bidrag.
                    ["interest_rate"] = 5.36m,
                    ["contribution_rate"] = 0m,
                    ["remaining_loan_term"] = 25,
                    ["loan_variant"] = "Fastforrentet",
                });
            }
        }

        return property;
    }

    private static JsonObject ReadProperty(long propertiesStart, PropertyLocation location)
    {
        using var stream = OpenCatalog();
        stream.Position = propertiesStart + location.BlockOffset;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        var length = location.Offset + location.Length;
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            gzip.ReadExactly(buffer.AsSpan(0, length));
            return JsonNode.Parse(buffer.AsSpan(location.Offset, location.Length))!.AsObject();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static string Segment(string path, string prefix) => Uri.UnescapeDataString(path[prefix.Length..]);

    private static string Normalised(string text) =>
        string.Join(' ', text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static HttpResponseMessage Json(JsonNode body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage NotFound() => new(HttpStatusCode.NotFound);

    private static Stream OpenCatalog() =>
        typeof(SeededRaadtilboligHandler).Assembly.GetManifestResourceStream("raadtilbolig-homes.bin")
            ?? throw new InvalidOperationException("The embedded raadtilbolig-homes.bin is missing.");

    private static HomeIndex Load()
    {
        using var stream = OpenCatalog();
        Span<byte> header = stackalloc byte[2 * sizeof(int)];
        stream.ReadExactly(header);
        var compressedIndex = new byte[BinaryPrimitives.ReadInt32LittleEndian(header)];
        var count = BinaryPrimitives.ReadInt32LittleEndian(header[sizeof(int)..]);
        stream.ReadExactly(compressedIndex);
        var propertiesStart = stream.Position;
        using var gzip = new GZipStream(new MemoryStream(compressedIndex), CompressionMode.Decompress);
        using var index = new StreamReader(gzip);

        var rows = new SearchRow[count];
        var bySlug = new Dictionary<string, PropertyLocation>(rows.Length, StringComparer.Ordinal);
        var byTrigram = new Dictionary<ulong, List<int>>();
        for (var rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            using var document = JsonDocument.Parse(index.ReadLine() ?? throw new EndOfStreamException("The address index is incomplete."));
            var row = document.RootElement;
            var address = row[0].GetString()!;
            var slug = row[1].GetString()!;
            var normalised = Normalised(address);
            for (var i = 0; i + 2 < normalised.Length; i++)
            {
                var trigram = Trigram(normalised, i);
                if (!byTrigram.TryGetValue(trigram, out var matches))
                {
                    matches = [];
                    byTrigram.Add(trigram, matches);
                }

                if (matches.Count == 0 || matches[^1] != rowIndex)
                {
                    matches.Add(rowIndex);
                }
            }

            rows[rowIndex] = new SearchRow(address, normalised, slug, row[2].GetInt32());
            bySlug.Add(slug, new PropertyLocation(row[3].GetInt32(), row[4].GetInt32(), row[5].GetInt32()));
        }

        if (index.ReadLine() is not null)
        {
            throw new InvalidDataException("The address index has more rows than declared.");
        }

        return new HomeIndex(rows, bySlug, byTrigram, propertiesStart);
    }
}
