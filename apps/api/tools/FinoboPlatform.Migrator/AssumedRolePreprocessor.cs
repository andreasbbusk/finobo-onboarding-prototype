using DbUp.Engine;

namespace FinoboPlatform.Migrator;

/// <summary>
/// Runs a script as another role, which then owns what it creates. The role is reset before
/// commit so the journal entry stays the connecting role's.
/// </summary>
internal sealed class AssumedRolePreprocessor(string role) : IScriptPreprocessor
{
    /// <inheritdoc/>
    public string Process(string contents) =>
        $"set local role {role};{Environment.NewLine}{contents}{Environment.NewLine}reset role;";
}
