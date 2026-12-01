using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth;

namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>What signup needs to know about a person row it might write onto.</summary>
/// <param name="Phone">The row's number, canonical E.164.</param>
/// <param name="IsLiveInvited">A live household invite names this person.</param>
/// <param name="HasInvite">Any household invite names this person, live or not.</param>
/// <param name="HasOtherMemberWithLogin">Another member of this household has a login; signup placeholders have none.</param>
public sealed record ExistingPerson(
    Guid Id,
    string? Phone,
    bool HasLogin,
    bool IsLiveInvited,
    bool HasInvite,
    bool HasOtherMemberWithLogin,
    bool HasCompletedOnboarding)
{
    /// <summary>An unfinished signup on this proved number, named by no invite.</summary>
    public bool IsAbandonedSignupFrom(string verifiedPhone) =>
        !HasLogin && !HasInvite && !HasOtherMemberWithLogin && !HasCompletedOnboarding
        && string.Equals(Phone, verifiedPhone, StringComparison.Ordinal);

    /// <summary>A live invite, or a person no invite names and no one with a login shares a household with.</summary>
    public bool MayKeepSignupLogin => IsLiveInvited || (!HasInvite && !HasOtherMemberWithLogin);

    /// <summary>409 when the row has a login, 400 otherwise.</summary>
    public AppException EmailRefusal() =>
        HasLogin
            ? new ConflictException(AuthModuleMessages.AccountAlreadyExists)
            : new BadRequestException(OnboardingMessages.EmailAlreadyInUse);
}
