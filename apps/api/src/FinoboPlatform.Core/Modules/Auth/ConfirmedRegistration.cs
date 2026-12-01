using FinoboPlatform.Core.Identity;

namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>A registration that finished: the person the new account owns, and its first session.</summary>
/// <param name="PersonId">The person the account was linked to, which the onboarding funnel then stamps.</param>
/// <param name="Granted">The account and the session, in the shape a sign-in answers with.</param>
/// <param name="Name">What <see cref="Registration.NameAsync"/> writes; null where the person row lacks either half.</param>
public sealed record ConfirmedRegistration(Guid PersonId, Authentication Granted, AccountName? Name);
