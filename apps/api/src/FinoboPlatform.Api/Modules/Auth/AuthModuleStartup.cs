using FinoboPlatform.Api.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Email;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;

namespace FinoboPlatform.Api.Modules.Auth;

/// <summary>Registers what the auth endpoints resolve.</summary>
internal static class AuthModuleStartup
{
    // Over 30 lines, left flat: independent registrations that helpers would only rename.
    /// <summary>Registers the auth service, the collaborators its endpoints resolve, and the plus-address policy.</summary>
    internal static void AddAuthModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // A factory because ValidateOnBuild resolves every visible implementation type and the
        // provider clients exist only where configured. See docs/api/reference/cross-cutting.md.
        builder.Services.AddScoped(scope => new PasswordRotation(
            scope.GetRequiredService<IIdentityProvider>(),
            scope.GetRequiredService<IIdentityAdministration>(),
            scope.GetRequiredService<IRevocationFloorWriter>(),
            scope.GetRequiredService<IPersonContactLookup>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<ILogger<PasswordRotation>>()));

        builder.Services.AddScoped(scope => new PasswordReset(
            scope.GetRequiredService<IPasswordResetFlowRepository>(),
            scope.GetRequiredService<IIdentityPasswordReset>(),
            scope.GetRequiredService<IIdentityProvider>(),
            scope.GetRequiredService<IIdentityAdministration>(),
            scope.GetRequiredService<IPersonAccountLookup>(),
            scope.GetRequiredService<IRevocationFloorWriter>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<ILogger<PasswordReset>>()));

        builder.Services.AddPlatformEmail(EmailSettings(builder));
        builder.AddPlatformPlusAddressPolicy();

        builder.Services.AddScoped(scope => new EmailChange(
            scope.GetRequiredService<IEmailChangeFlowRepository>(),
            scope.GetRequiredService<IEmailClient>(),
            scope.GetRequiredService<IPersonContactLookup>(),
            scope.GetRequiredService<IPersonContactMirror>(),
            scope.GetRequiredService<IIdentityAdministration>(),
            scope.GetRequiredService<PlusAddressPolicy>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<ILogger<EmailChange>>()));

        builder.Services.AddScoped(scope => new PhoneChange(
            scope.GetRequiredService<IPhoneChangeFlowRepository>(),
            scope.GetRequiredService<ISmsClient>(),
            scope.GetRequiredService<IPersonContactLookup>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<ILogger<PhoneChange>>()));

        builder.Services.AddPlatformIssueReporting();

        builder.Services.AddScoped(scope => new Registration(
            scope.GetRequiredService<ISignUpFlowRepository>(),
            scope.GetRequiredService<IIdentityRegistration>(),
            scope.GetRequiredService<IIdentityAdministration>(),
            scope.GetRequiredService<IPersonProvisioner>(),
            scope.GetRequiredService<IHouseholdService>(),
            scope.GetRequiredService<PlusAddressPolicy>(),
            scope.GetRequiredService<IInviteeRepository>(),
            scope.GetRequiredService<IAnalyticsClient>(),
            scope.GetRequiredService<IIssueReporter>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<ILogger<Registration>>()));

        builder.Services.AddScoped(scope => new InviteRegistration(
            scope.GetRequiredService<IInviteeRepository>(),
            scope.GetRequiredService<Registration>(),
            scope.GetRequiredService<PlusAddressPolicy>()));

        builder.Services.AddScoped(scope => new AuthService(
            scope.GetRequiredService<IIdentityProvider>(),
            scope.GetRequiredService<IIdentityAdministration>(),
            scope.GetRequiredService<IPersonProvisioner>(),
            scope.GetRequiredService<IRevocationFloorWriter>(),
            scope.GetRequiredService<PlusAddressPolicy>(),
            scope.GetRequiredService<IAnalyticsClient>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<ILogger<AuthService>>()));
    }

    private static ResendOptions EmailSettings(WebApplicationBuilder builder)
    {
        var options = ResendOptions.From(builder.Configuration);
        options.LogWhenUnconfigured = PlatformEnvironments.LogsInsteadOfSending(builder.Environment);

        return options;
    }
}
