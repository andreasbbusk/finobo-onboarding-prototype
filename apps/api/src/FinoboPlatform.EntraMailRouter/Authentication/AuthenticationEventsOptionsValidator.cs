using Microsoft.Extensions.Options;

namespace FinoboPlatform.EntraMailRouter.Authentication;

/// <summary>Refuses an incomplete section, so a revision without its tenant or client id never starts.</summary>
internal sealed class AuthenticationEventsOptionsValidator : IValidateOptions<AuthenticationEventsOptions>
{
    /// <summary>Collects every failure, so one restart names the whole set.</summary>
    public ValidateOptionsResult Validate(string? name, AuthenticationEventsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        RequireHttps(nameof(options.Instance), options.Instance, failures);
        RequireGuid(nameof(options.TenantId), options.TenantId, failures);
        RequireGuid(nameof(options.ClientId), options.ClientId, failures);
        RequireAbsoluteUri(nameof(options.AppIdUri), options.AppIdUri, failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void RequireHttps(string key, string? value, List<string> failures)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            failures.Add($"{Key(key)} is not an https URL.");
        }
    }

    private static void RequireGuid(string key, string? value, List<string> failures)
    {
        if (!Guid.TryParse(value, out _))
        {
            failures.Add($"{Key(key)} is not a GUID.");
        }
    }

    private static void RequireAbsoluteUri(string key, string? value, List<string> failures)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out _))
        {
            failures.Add($"{Key(key)} is not an absolute URI.");
        }
    }

    private static string Key(string name) => $"{AuthenticationEventsOptions.SectionName}:{name}";
}
