namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>Which of the two calls a failure came from.</summary>
internal enum AddressOperation
{
    /// <summary><c>GET /v3/autocomplete/{query}</c>.</summary>
    Search,

    /// <summary><c>GET /v3/bolig/{slug}</c>.</summary>
    Enrich,
}
