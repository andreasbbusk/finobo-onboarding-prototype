namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>Collects a write's properties by HubSpot name.</summary>
internal sealed class ContactProperties
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    /// <summary>The properties set so far.</summary>
    internal IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>Sets <paramref name="name"/> to the trimmed value, leaving a blank one out so no field is emptied.</summary>
    internal void Set(string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            _values[name] = value.Trim();
        }
    }
}
