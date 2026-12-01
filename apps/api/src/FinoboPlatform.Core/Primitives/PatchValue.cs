namespace FinoboPlatform.Core.Primitives;

/// <summary>
/// One field of a partial update: whether the caller sent it, and what they sent. <c>default</c>
/// is the absent case, so a field nobody set is absent without anyone saying so.
/// </summary>
/// <param name="Provided">Whether the request carried this field at all.</param>
/// <param name="Value">What it carried, which may legitimately be null.</param>
public readonly record struct PatchValue<T>(bool Provided, T Value)
{
    /// <summary>
    /// Hands the value to <paramref name="write"/> only if the caller sent this field. Null is a
    /// value like any other: <c>(true, null)</c> writes null, which is how a column is cleared.
    /// </summary>
    public void ApplyTo(Action<T> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        if (Provided)
        {
            write(Value);
        }
    }

    /// <summary>The sent value, or <paramref name="existing"/> when this field was omitted.</summary>
    public T OrExisting(T existing) => Provided ? Value : existing;
}
