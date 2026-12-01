using System.Globalization;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Address.Provider;

namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>
/// A Raadtilbolig call with no answer, as an exception so it unwinds out of the token provider and the
/// readers. It never leaves this namespace, keeping <see cref="IAddressProvider"/> provider-neutral, and
/// its message carries only kind and status.
/// </summary>
internal sealed class RaadtilboligException : Exception
{
    /// <param name="status">The status the provider answered with, where it answered.</param>
    /// <param name="issues"><c>path:code</c> pairs only — never values.</param>
    /// <param name="innerException">The transport failure behind it.</param>
    internal RaadtilboligException(
        AddressProviderFailureKind kind,
        int? status = null,
        IReadOnlyList<string>? issues = null,
        Exception? innerException = null)
        : base(Describe(kind, status), innerException) =>
        // `this`, not the transport failure, so the 502's cause carries the kind and status that tell a stall
        // from a rate limit. The transport failure stays reachable as the inner exception.
        Failure = new AddressProviderFailure(kind)
        {
            Status = status,
            Issues = issues,
            Cause = this,
        };

    /// <summary>The failure as the port reports it.</summary>
    internal AddressProviderFailure Failure { get; }

    private static string Describe(AddressProviderFailureKind kind, int? status)
    {
        var detail = status is { } code
            ? string.Create(CultureInfo.InvariantCulture, $" (status {code})")
            : string.Empty;

        return $"Raadtilbolig request failed: {AddressProviderFailureKinds.WireValue(kind)}{detail}";
    }
}
