using System.ComponentModel.DataAnnotations;
using FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.OpenApi.Document;

// shortcut: a maximum sent with 17 or more trailing zeros can convert to a double past it and be refused, upgrade to a
// decimal comparison when a client sends padded numbers.
/// <summary>
/// Refuses a decimal with more than <see cref="Decimals"/> places. A double <c>[Range(0d, …)]</c> beside it is then
/// exact for a value written with at most that many places, up to <see cref="DanishKroner.MaximumAmount"/>. Not
/// <c>[Range(0, …)]</c>, whose int overload rounds the value first. On a response field nothing calls it, and the
/// contract tests and the non-Production response middleware hold the <c>multipleOf</c> it publishes.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class MaxDecimalsAttribute(int decimals)
    : ValidationAttribute($"The {{0}} field must have at most {decimals} decimals.")
{
    /// <summary>The most decimal places the field may carry.</summary>
    public int Decimals { get; } = decimals;

    /// <summary>Whether the value is absent or a decimal with at most <see cref="Decimals"/> places.</summary>
    public override bool IsValid(object? value) =>
        value is null || (value is decimal amount && DecimalPlaces.AtMost(amount, Decimals));
}
