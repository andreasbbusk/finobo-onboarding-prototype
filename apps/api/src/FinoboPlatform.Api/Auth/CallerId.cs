using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.Api.Auth;

/// <summary>The authenticated account a request acts as.</summary>
internal static class CallerId
{
    /// <summary>The account id <paramref name="auth"/> established.</summary>
    internal static Guid Of(IAuthContext auth)
    {
        ArgumentNullException.ThrowIfNull(auth);

        return auth.Caller.User.Id;
    }
}
