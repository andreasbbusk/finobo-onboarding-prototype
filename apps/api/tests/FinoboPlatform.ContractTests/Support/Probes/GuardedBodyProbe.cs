using System.ComponentModel.DataAnnotations;

namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>
/// A body that fails validation on its own, so a 400 can lose to the 401. Public, because
/// <c>AddValidation</c>'s source generator skips an internal type with no diagnostic.
/// </summary>
public sealed record GuardedBodyProbe([property: Required][property: EmailAddress] string Email);
