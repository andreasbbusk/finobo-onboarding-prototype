using System.Diagnostics.CodeAnalysis;
using FinoboPlatform.Core.Identity.Failures;

namespace FinoboPlatform.Core.Identity.Results;

/// <summary>The outcome of reading the directory for an account, where none found is a success.</summary>
/// <param name="AccountId">The account found, or null where the directory named none.</param>
public sealed record DirectoryLookup(Guid? AccountId, IdentityFailure? Failure)
{
    /// <summary>Whether the directory answered, whether or not it named an account.</summary>
    [MemberNotNullWhen(false, nameof(Failure))]
    public bool IsSuccess => Failure is null;
}
