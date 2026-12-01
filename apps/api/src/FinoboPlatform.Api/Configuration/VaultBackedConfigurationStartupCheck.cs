using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Database;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Meetings;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.Infrastructure.Raadtilbolig;

namespace FinoboPlatform.Api.Configuration;

/// <summary>
/// Asserts a vault-backed revision is complete during host start. Failure fails
/// <c>Host.StartAsync</c>, so the revision never passes its startup probe.
/// </summary>
internal sealed class VaultBackedConfigurationStartupCheck(IConfiguration configuration) : IHostedService
{
    /// <summary>
    /// Shortest usable HMAC-SHA256 secret, for the onboarding proof and the meetings email key: a key
    /// shorter than the 32-byte digest is the weakest part of the tag it produces.
    /// </summary>
    private const int MinimumHmacSecretLength = 32;

    private static readonly string[] RequiredKeys =
    [
        PlatformConnectionStringKey,
        Key(TrustedProxyOptions.SectionName, nameof(TrustedProxyOptions.Secret)),
        OnboardingProofSecretKey,
        MeetingsEmailKeySecretKey,

        // Without any of these no customer can sign in. Staff is not required: there is no staff site (D133).
        Key(EntraOptions.CustomersSectionName, nameof(EntraOptions.Instance)),
        Key(EntraOptions.CustomersSectionName, nameof(EntraOptions.TenantId)),
        Key(EntraOptions.CustomersSectionName, nameof(EntraOptions.ClientId)),
        Key(EntraOptions.CustomersSectionName, nameof(EntraOptions.Domain)),
        Key(EntraOptions.CustomersSectionName, nameof(EntraOptions.NativeClientId)),
        Key(EntraOptions.CustomersSectionName, nameof(EntraOptions.GraphCertificate)),
    ];

    /// <summary>Runs the configuration assertion before the host serves a request.</summary>
    /// <exception cref="InvalidOperationException">Any required value is missing or unusable.</exception>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Collected so one restart names the whole set.
        var failures = new List<string>();

        RequirePresence(failures);
        RequireUsableValues(failures);

        return failures.Count == 0
            ? Task.CompletedTask
            : throw new InvalidOperationException(
                "This host reads a vault, so its configuration has to be complete: " +
                string.Join(" ", failures));
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static string Key(string section, string name) => $"{section}:{name}";

    private static string PlatformConnectionStringKey =>
        Key("ConnectionStrings", PlatformDatabaseStartup.ConnectionStringName);

    private static string OnboardingProofSecretKey =>
        Key(OnboardingProofOptions.SectionName, nameof(OnboardingProofOptions.Secret));

    private static string MeetingsEmailKeySecretKey =>
        Key(MeetingsOptions.SectionName, nameof(MeetingsOptions.EmailKeySecret));

    private void RequirePresence(List<string> failures)
    {
        foreach (var key in RequiredKeys)
        {
            if (Value(key) is null)
            {
                failures.Add($"{key} is not configured.");
            }
        }
    }

    private void RequireUsableValues(List<string> failures)
    {
        RequireHmacLength(OnboardingProofSecretKey, failures);
        RequireHmacLength(MeetingsEmailKeySecretKey, failures);

        RequireHttps(Key(RaadtilboligOptions.SectionName, nameof(RaadtilboligOptions.BaseAddress)), failures);
        RequireHttps(Key(RaadtilboligOptions.SectionName, nameof(RaadtilboligOptions.CognitoTokenUrl)), failures);
        RequireHttps(Key(EntraOptions.CustomersSectionName, nameof(EntraOptions.Instance)), failures);
        RequireHttps(Key(HubSpotOptions.SectionName, nameof(HubSpotOptions.BaseAddress)), failures);
    }

    private void RequireHmacLength(string key, List<string> failures)
    {
        if (Value(key) is { } secret && secret.Length < MinimumHmacSecretLength)
        {
            failures.Add($"{key} is shorter than {MinimumHmacSecretLength} characters.");
        }
    }

    // Credentials ride these requests; plaintext would put a client secret on the wire.
    private void RequireHttps(string key, List<string> failures)
    {
        if (Value(key) is not { } url)
        {
            return;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            failures.Add($"{key} is not an https URL.");
        }
    }

    /// <summary>The value at <paramref name="key"/>, with blank read as absent.</summary>
    private string? Value(string key) =>
        configuration[key]?.Trim() is { Length: > 0 } value ? value : null;
}
