using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.UnitTests.Support.Doubles;

namespace FinoboPlatform.UnitTests.Modules.Auth;

/// <summary>The service under test with every seam it reaches, so a test names only its subject.</summary>
internal sealed class AuthFlow
{
    /// <summary>The instant the clock every seam shares reports.</summary>
    internal static readonly DateTimeOffset Now = new(2026, 9, 9, 11, 13, 12, 668, TimeSpan.Zero);

    /// <summary>Builds the flow: the service, and the two collaborators these tests reach through it.</summary>
    internal AuthFlow()
    {
        Logger = new RecordingLogger<AuthService>();
        Passwords = new PasswordRotation(
            Identity,
            Identity,
            Floors,
            Contact,
            new FixedClock(Now),
            new RecordingLogger<PasswordRotation>());
        Identity.Journal = Journal;
        Resetter.Journal = Journal;
        Floors.Journal = Journal;
        ResetLogger = new RecordingLogger<PasswordReset>();
        Resets = new PasswordReset(
            ResetFlows,
            Resetter,
            Identity,
            Identity,
            Accounts,
            Floors,
            new FixedClock(Now),
            ResetLogger);
        RegistrationLogger = new RecordingLogger<Registration>();
        Registrations = new Registration(
            Flows,
            Registrar,
            Identity,
            People,
            Household,
            Addresses,
            Invitees,
            Analytics,
            Issues,
            new FixedClock(Now),
            RegistrationLogger);
        Service = new AuthService(
            Identity,
            Identity,
            People,
            Floors,
            Addresses,
            Analytics,
            new FixedClock(Now),
            Logger);
    }

    /// <summary>The subject.</summary>
    internal AuthService Service { get; }

    /// <summary>A registration over the same doubles but with the given directory and clock.</summary>
    internal Registration RegistrationOver(IIdentityAdministration directory, TimeProvider clock) =>
        new(Flows, Registrar, directory, People, Household, Addresses, Invitees, Analytics, Issues, clock, RegistrationLogger);

    /// <summary>What the service reached instead of the identity provider.</summary>
    internal ScriptedIdentityProvider Identity { get; } = new();

    /// <summary>What the service asked for a person row.</summary>
    internal RecordingPersonProvisioner People { get; } = new();

    /// <summary>What a plain sign-up asked to provision a household.</summary>
    internal ScriptedHouseholdService Household { get; } = new();

    /// <summary>The policy every sign-in and sign-up runs the address through, in its strict mode.</summary>
    internal PlusAddressPolicy Addresses { get; } = new(PlusAddressMode.RefuseAll);

    /// <summary>Whether the person a sign-up confirm is about may still be linked.</summary>
    internal ScriptedInviteeRepository Invitees { get; } = new();

    /// <summary>The registration flow the sign-up endpoints resolve.</summary>
    internal Registration Registrations { get; }

    /// <summary>What the registration reached instead of the provider's sign-up flow.</summary>
    internal ScriptedIdentityRegistration Registrar { get; } = new();

    /// <summary>The registration rows the flow was held in.</summary>
    internal ScriptedSignUpFlowRepository Flows { get; } = new();

    /// <summary>What a rollback the directory refused was reported to.</summary>
    internal RecordingIssueReporter Issues { get; } = new();

    /// <summary>What the two funnel events were captured against.</summary>
    internal RecordingAnalyticsClient Analytics { get; } = new();

    /// <summary>The password change the service delegates to.</summary>
    internal PasswordRotation Passwords { get; }

    /// <summary>The password reset the forgot-password endpoints resolve.</summary>
    internal PasswordReset Resets { get; }

    /// <summary>What the reset reached instead of the provider's reset flow.</summary>
    internal ScriptedIdentityPasswordReset Resetter { get; } = new();

    /// <summary>The reset rows the flow was held in.</summary>
    internal ScriptedPasswordResetFlowRepository ResetFlows { get; } = new();

    /// <summary>What the reset asked which account an address belongs to.</summary>
    internal ScriptedPersonAccountLookup Accounts { get; } = new();

    /// <summary>The one order the reset's provider calls, directory calls and floor write share.</summary>
    internal CallJournal Journal { get; } = new();

    /// <summary>Every revocation floor the service or the rotation raised.</summary>
    internal RecordingRevocationFloor Floors { get; } = new();

    /// <summary>What the rotation read the caller's address through.</summary>
    internal ScriptedPersonContact Contact { get; } = new();

    /// <summary>What the service logged.</summary>
    internal RecordingLogger<AuthService> Logger { get; }

    /// <summary>What the registration logged, its classifier's lines included.</summary>
    internal RecordingLogger<Registration> RegistrationLogger { get; }

    /// <summary>What the reset logged, its classifier's lines included.</summary>
    internal RecordingLogger<PasswordReset> ResetLogger { get; }
}
