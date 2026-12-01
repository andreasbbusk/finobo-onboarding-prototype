namespace FinoboPlatform.Infrastructure.Calculators;

/// <summary>The startup failure for a calculator setting, named by its full configuration path.</summary>
internal static class SettingRefusal
{
    /// <summary>A refusal of a setting in <paramref name="section"/>, saying what is wrong with it.</summary>
    internal static InvalidOperationException Of(string section, string problem) => new($"{section}:{problem}.");

    /// <summary>A refusal of a setting the engine refused, carrying the engine's reason.</summary>
    internal static InvalidOperationException Of(string section, string problem, ArgumentException refusal) =>
        new($"{section}:{problem}. {refusal.Message}", refusal);
}
