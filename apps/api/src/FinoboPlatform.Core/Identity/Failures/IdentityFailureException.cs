using System.Globalization;

namespace FinoboPlatform.Core.Identity.Failures;

/// <summary>The cause of an identity-provider 502; never thrown alone.</summary>
public sealed class IdentityFailureException : Exception
{
    /// <summary>Wraps a provider failure as the cause of the error it produced.</summary>
    public IdentityFailureException(IdentityFailure failure, IdentityOperation operation)
        : base(Describe(failure, operation), failure.Cause)
    {
        Failure = failure;
        Operation = operation;
    }

    /// <summary>Status and code as the transport reported them.</summary>
    public IdentityFailure Failure { get; }

    /// <summary>The call that failed.</summary>
    public IdentityOperation Operation { get; }

    // Guarded here: the base call reads failure.Cause before the constructor body runs.
    private static string Describe(IdentityFailure failure, IdentityOperation operation)
    {
        ArgumentNullException.ThrowIfNull(failure);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"Identity provider {operation.WireValue()} failed with status {failure.Status} and code {failure.Code}");
    }
}
