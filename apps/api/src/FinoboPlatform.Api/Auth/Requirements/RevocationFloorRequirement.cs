using Microsoft.AspNetCore.Authorization;

namespace FinoboPlatform.Api.Auth.Requirements;

/// <summary>An access token issued no earlier than the account's revocation floor.</summary>
internal sealed class RevocationFloorRequirement : IAuthorizationRequirement;
