using Microsoft.AspNetCore.Authorization;

namespace FinoboPlatform.Api.Auth.Requirements;

/// <summary>A signed, unexpired phone-verified proof cookie.</summary>
internal sealed class PhoneVerifiedProofRequirement : IAuthorizationRequirement;
