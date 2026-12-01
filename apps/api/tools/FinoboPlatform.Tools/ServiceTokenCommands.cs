using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Administration;

namespace FinoboPlatform.Tools;

/// <summary>
/// The CLI's <c>create</c>, <c>revoke</c> and <c>list</c> over <see cref="ServiceTokenAdministration"/>,
/// printed to an injected <see cref="TextWriter"/> so the output is assertable. See <c>docs/api/shared/service-tokens.md</c>.
/// </summary>
internal sealed class ServiceTokenCommands(ServiceTokenAdministration administration, TextWriter output)
{
    /// <summary>The one-line usage banner, printed for any argument list the CLI rejects.</summary>
    internal const string Usage =
        "Usage: token <create|revoke|list> [--purpose hubspot_sync] " +
        "[--name <label>] [--id <uuid>] [--expires <iso8601>]";

    /// <summary>Runs the command named by the first argument.</summary>
    /// <exception cref="ServiceTokenUsageException">The command is missing or unknown.</exception>
    internal Task RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (arguments.Count == 0)
        {
            throw new ServiceTokenUsageException(Usage);
        }

        var flags = CommandLineFlags.Parse([.. arguments.Skip(1)]);

        return arguments[0] switch
        {
            "create" => CreateAsync(flags, cancellationToken),
            "revoke" => RevokeAsync(flags, cancellationToken),
            "list" => ListAsync(flags, cancellationToken),
            _ => throw new ServiceTokenUsageException(Usage),
        };
    }

    private async Task CreateAsync(CommandLineFlags flags, CancellationToken cancellationToken)
    {
        var purpose = flags.Purpose();
        var name = flags.TextOr("name", "unnamed");
        var expiresAt = flags.ExpiresAt();

        var minted = await ReportingAsync(
            "create service token",
            () => administration.CreateAsync(purpose, name, expiresAt, cancellationToken));

        await WriteLineAsync(
            $"Created service token {minted.Id} (purpose={purpose.WireValue()}, name={name}).");
        await WriteLineAsync("\nPlaintext — shown once, copy it now:\n");
        await WriteLineAsync($"  {minted.Token}\n");
    }

    private async Task RevokeAsync(CommandLineFlags flags, CancellationToken cancellationToken)
    {
        var tokenId = flags.TokenId();

        await ReportingAsync(
            "revoke service token",
            () => administration.RevokeAsync(tokenId, cancellationToken));
        await WriteLineAsync($"Revoked service token {tokenId}.");
    }

    private async Task ListAsync(CommandLineFlags flags, CancellationToken cancellationToken)
    {
        var purpose = flags.Purpose();
        var active = await ReportingAsync(
            "list service tokens",
            () => administration.ListActiveAsync(purpose, cancellationToken));

        if (active.Count == 0)
        {
            await WriteLineAsync($"No active service tokens for purpose {purpose.WireValue()}.");

            return;
        }

        foreach (var line in ServiceTokenTable.Render(active))
        {
            await WriteLineAsync(line);
        }
    }

    /// <summary>Runs one operation, naming the command in front of whatever failed.</summary>
    private static async Task<T> ReportingAsync<T>(string operation, Func<Task<T>> work)
    {
        try
        {
            return await work();
        }
        // ServiceTokenNotFoundException passes through: "nothing matched" and "nothing was reached" read alike
        // on a terminal and mean opposite things during a leak response.
        catch (Exception failure) when (failure is not ServiceTokenNotFoundException)
        {
            throw new ServiceTokenCommandException($"Failed to {operation}: {failure.Message}", failure);
        }
    }

    /// <inheritdoc cref="ReportingAsync{T}(string, Func{Task{T}})"/>
    private static async Task ReportingAsync(string operation, Func<Task> work) =>
        await ReportingAsync(
            operation,
            async () =>
            {
                await work();

                return true;
            });

    private Task WriteLineAsync(string line) => output.WriteLineAsync(line);
}
