using System.Globalization;
using FinoboPlatform.Core.ServiceTokens;

namespace FinoboPlatform.Tools;

/// <summary>The <c>--flag value</c> pairs after the command word.</summary>
internal sealed class CommandLineFlags
{
    private readonly Dictionary<string, string> _flags;

    private CommandLineFlags(Dictionary<string, string> flags) => _flags = flags;

    /// <summary>Reads the arguments in pairs; a trailing flag with no value is dropped.</summary>
    internal static CommandLineFlags Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var flags = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index + 1 < arguments.Count; index += 2)
        {
            var name = arguments[index].StartsWith("--", StringComparison.Ordinal)
                ? arguments[index][2..]
                : arguments[index];

            if (name.Length > 0)
            {
                flags[name] = arguments[index + 1];
            }
        }

        return new CommandLineFlags(flags);
    }

    /// <summary>The flag's value, or <paramref name="fallback"/> when it was not given.</summary>
    internal string TextOr(string name, string fallback) =>
        _flags.TryGetValue(name, out var value) ? value : fallback;

    /// <summary>
    /// The purpose the operation applies to. Required with no default: one that silently
    /// defaulted would mint into the wrong integration during a rotation.
    /// </summary>
    /// <exception cref="ServiceTokenUsageException"><c>--purpose</c> is missing or unknown.</exception>
    internal ServiceTokenPurpose Purpose()
    {
        if (_flags.TryGetValue("purpose", out var value) &&
            ServiceTokenPurposes.TryParse(value, out var purpose))
        {
            return purpose;
        }

        var allowed = string.Join(", ", ServiceTokenPurposes.All.Select(candidate => candidate.WireValue()));

        throw new ServiceTokenUsageException($"--purpose must be one of: {allowed}");
    }

    /// <summary>The token to revoke.</summary>
    /// <exception cref="ServiceTokenUsageException"><c>--id</c> is missing or not a GUID.</exception>
    internal Guid TokenId() =>
        _flags.TryGetValue("id", out var value) && Guid.TryParse(value, out var tokenId)
            ? tokenId
            : throw new ServiceTokenUsageException("revoke requires --id <uuid>");

    /// <summary>An optional hard expiry.</summary>
    /// <returns>The instant, or <see langword="null"/> for a token that never expires.</returns>
    /// <exception cref="ServiceTokenUsageException"><c>--expires</c> is not ISO 8601.</exception>
    internal DateTimeOffset? ExpiresAt()
    {
        if (!_flags.TryGetValue("expires", out var value))
        {
            return null;
        }

        // AssumeUniversal, so an offset-less literal is UTC: otherwise `2026-12-31T23:00:00` on a Danish
        // laptop becomes 22:00 UTC, a rotation window an hour early.
        return DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var expiresAt)
            ? expiresAt
            : throw new ServiceTokenUsageException($"--expires must be an ISO 8601 timestamp: {value}");
    }
}
