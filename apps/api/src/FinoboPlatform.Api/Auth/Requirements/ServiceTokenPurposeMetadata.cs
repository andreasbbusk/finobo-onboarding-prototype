using FinoboPlatform.Core.ServiceTokens;

namespace FinoboPlatform.Api.Auth.Requirements;

/// <summary>The purpose an endpoint's service token must be minted for.</summary>
internal sealed record ServiceTokenPurposeMetadata(ServiceTokenPurpose Purpose);
