using FinoboPlatform.Core.ServiceTokens.Administration;
using FinoboPlatform.Tools;
using Microsoft.Extensions.DependencyInjection;

// Rotation procedure: docs/service-tokens.md. Design:
// docs/api/shared/service-tokens.md.
try
{
    await using var provider = ServiceTokenHost.Build();
    await using var scope = provider.CreateAsyncScope();

    var commands = new ServiceTokenCommands(
        scope.ServiceProvider.GetRequiredService<ServiceTokenAdministration>(),
        Console.Out);

    await commands.RunAsync(args, CancellationToken.None);

    return 0;
}
catch (Exception failure)
{
    // The message and not the stack: every failure reaching here is one an operator acts
    // on — a mistyped flag, an unreachable database — and a stack trace buries both.
    await Console.Error.WriteLineAsync(failure.Message);

    return 1;
}
