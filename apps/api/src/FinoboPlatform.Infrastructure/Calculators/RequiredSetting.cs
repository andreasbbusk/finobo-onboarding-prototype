namespace FinoboPlatform.Infrastructure.Calculators;

/// <summary>Reads a calculator setting, none of which has a default in code.</summary>
internal static class RequiredSetting
{
    // appsettings.json carries every calculator setting, so a missing one is a broken deployment.
    /// <summary>The value of a setting in <paramref name="section"/>.</summary>
    /// <exception cref="InvalidOperationException">The setting is not set.</exception>
    internal static T Of<T>(T? value, string section, string setting)
        where T : struct =>
        value ?? throw NotSet(section, setting);

    /// <summary>The text of a setting in <paramref name="section"/>.</summary>
    /// <exception cref="InvalidOperationException">The setting is not set.</exception>
    internal static string Of(string? value, string section, string setting) => value ?? throw NotSet(section, setting);

    /// <summary>The refusal of a setting in <paramref name="section"/> that is not set.</summary>
    internal static InvalidOperationException NotSet(string section, string setting) =>
        SettingRefusal.Of(section, $"{setting} is not set");
}
