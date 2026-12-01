namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A random source drawing <paramref name="draws"/> in turn, so a random order can be fixed.</summary>
internal sealed class ScriptedRandom(params int[] draws) : Random
{
    private int _drawn;

    /// <summary>The next scripted draw.</summary>
    public override int Next() => draws[_drawn++];
}
