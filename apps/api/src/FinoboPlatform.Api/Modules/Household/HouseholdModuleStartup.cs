using FinoboPlatform.Api.Auth;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Api.Modules.Household;

/// <summary>Registers what the household endpoints resolve.</summary>
internal static class HouseholdModuleStartup
{
    // The key stays Auth:WebAppUrl. Staging deleted the auth type that used to bind it.
    private const string WebAppUrlKey = "Auth:WebAppUrl";

    // Appended as text, so a path already on the web URL is kept.
    private const string InvitePath = "/household/invite";

    /// <summary>Registers the household service, behind both ports it implements.</summary>
    internal static void AddHouseholdModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var inviteLandingUrl = InviteLandingUrl(builder.Configuration);

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.AddPlatformPlusAddressPolicy();

        // Through a factory, not as AddScoped<HouseholdService>(): ValidateOnBuild
        // resolves the constructor of any descriptor whose implementation type it can
        // see, and IHouseholdRepository is registered only where a connection string is.
        // See apps/api/docs/reference/cross-cutting.md.
        builder.Services.AddScoped(scope => new HouseholdService(
            scope.GetRequiredService<IHouseholdRepository>(),
            scope.GetRequiredService<IEmailClient>(),
            scope.GetRequiredService<PlusAddressPolicy>(),
            inviteLandingUrl));
        builder.Services.AddScoped<IHouseholdService>(sp => sp.GetRequiredService<HouseholdService>());
        builder.Services.AddScoped<IInvite<HouseholdInvite>>(sp => sp.GetRequiredService<HouseholdService>());
    }

    /// <summary>An absolute invite URL, or null when <c>Auth:WebAppUrl</c> is unset.</summary>
    /// <exception cref="InvalidOperationException">A configured web URL that is not absolute.</exception>
    private static Uri? InviteLandingUrl(ConfigurationManager configuration)
    {
        if (configuration[WebAppUrlKey]?.Trim() is not { Length: > 0 } webAppUrl)
        {
            return null;
        }

        return Uri.TryCreate($"{webAppUrl}{InvitePath}", UriKind.Absolute, out var url)
            ? url
            : throw new InvalidOperationException($"{WebAppUrlKey} is not an absolute URL: '{webAppUrl}'.");
    }
}
