using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The email client as <c>AddPlatformEmail</c> registers it, resolved from a request scope.</summary>
internal sealed class EmailTestHost : IDisposable
{
    /// <summary>The Resend key the configured client is given.</summary>
    internal const string ApiKey = "re_test";

    /// <summary>The configuration key the Resend key binds from.</summary>
    internal const string ApiKeySetting = $"{ResendOptions.SectionName}:{nameof(ResendOptions.ApiKey)}";

    private readonly ServiceProvider _provider;

    private readonly IServiceScope _scope;

    private EmailTestHost(IServiceCollection services, CapturingLoggerProvider logs)
    {
        Logs = logs;
        _provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _scope = _provider.CreateScope();
    }

    /// <summary>Whichever client the registration produced.</summary>
    internal IEmailClient Email => _scope.ServiceProvider.GetRequiredService<IEmailClient>();

    /// <summary>Every line the client logged.</summary>
    internal CapturingLoggerProvider Logs { get; }

    /// <summary>Every kind of mail, for a theory over each.</summary>
    public static TheoryData<EmailKind> Kinds => [.. Enum.GetValues<EmailKind>()];

    /// <summary>The address the configured client sends <paramref name="kind"/>'s mail from, distinct per kind.</summary>
    internal static string SenderAddress(EmailKind kind) => $"Finobo <{kind}@beta.finobo.test>";

    /// <summary>The key and an address for every kind of mail.</summary>
    internal static ResendOptions Configured()
    {
        var options = new ResendOptions { ApiKey = ApiKey };

        foreach (var kind in Enum.GetValues<EmailKind>())
        {
            options.Senders[kind] = SenderAddress(kind);
        }

        return options;
    }

    /// <summary>A configured Resend client, answered by <paramref name="handler"/>.</summary>
    /// <param name="timeout">Shortened by the stall case, so it is measured in milliseconds.</param>
    internal static EmailTestHost WithResend(ScriptedResendHandler handler, TimeSpan? timeout = null)
    {
        var options = Configured();
        options.Timeout = timeout ?? options.Timeout;

        var logs = new CapturingLoggerProvider();
        var services = Registered(options, logs);
        services.ConfigureHttpClientDefaults(builder =>
            builder.ConfigurePrimaryHttpMessageHandler(() => handler));

        return new EmailTestHost(services, logs);
    }

    /// <summary>Whatever <c>AddPlatformEmail</c> registers for these settings.</summary>
    internal static EmailTestHost With(ResendOptions options)
    {
        var logs = new CapturingLoggerProvider();

        return new EmailTestHost(Registered(options, logs), logs);
    }

    /// <summary>Disposes the scope and the provider.</summary>
    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static IServiceCollection Registered(ResendOptions options, CapturingLoggerProvider logs) =>
        new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(logs))
            .AddPlatformEmail(options);
}
