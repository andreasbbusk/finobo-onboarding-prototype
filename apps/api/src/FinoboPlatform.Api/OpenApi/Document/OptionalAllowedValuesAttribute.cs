using System.ComponentModel.DataAnnotations;

namespace FinoboPlatform.Api.OpenApi.Document;

/// <summary>
/// <see cref="AllowedValuesAttribute"/> for an <c>.optional()</c> field, since that attribute rejects
/// null and is <c>sealed</c>. See <c>docs/api/reference/schema-emission.md</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class OptionalAllowedValuesAttribute : ValidationAttribute
{
    /// <summary>Declares the values this field may carry.</summary>
    /// <param name="values">The values the field may carry when it carries one.</param>
    public OptionalAllowedValuesAttribute(params object[] values)
        : base("The {0} field does not equal any of the permitted values.") =>
        Values = values;

    /// <summary>The permitted values, in the order the contract declares them.</summary>
    public IReadOnlyList<object> Values { get; }

    /// <summary>Whether the value is absent or one of the permitted values.</summary>
    public override bool IsValid(object? value) =>
        value is null || Values.Contains(value);
}
