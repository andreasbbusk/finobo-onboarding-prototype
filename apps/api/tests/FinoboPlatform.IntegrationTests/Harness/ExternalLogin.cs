using Azure.Core;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>One login on an external server: the database principal and the identity behind it.</summary>
/// <param name="Principal">The role name the server matches the login against.</param>
/// <param name="Credential">The identity whose access token is presented as the password.</param>
internal sealed record ExternalLogin(string Principal, TokenCredential Credential);
