using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Email;
using FinoboPlatform.EntraMailRouter;
using FinoboPlatform.EntraMailRouter.Authentication;
using FinoboPlatform.EntraMailRouter.OtpSend;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The Entra mail router in memory, built from the composition its <c>Program</c> runs, with Resend answered in process.</summary>
internal sealed class EntraMailRouterHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private EntraMailRouterHost(WebApplication app, CapturingLoggerProvider logs, ScriptedResendHandler resend)
    {
        _app = app;
        Logs = logs;
        Resend = resend;
        Client = app.GetTestClient();
    }

    /// <summary>The Resend settings every host starts from; a test's own settings override them.</summary>
    // Each kind named, as the deployment names it, so a kind added without an address stops the host here too.
    internal static IReadOnlyDictionary<string, string?> ResendSettings { get; } =
        new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [EmailTestHost.ApiKeySetting] = EmailTestHost.ApiKey,
            [ResendOptions.SenderKey(EmailKind.Account)] = EmailTestHost.SenderAddress(EmailKind.Account),
        };

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>Everything the host logged, at every level and from every category.</summary>
    internal CapturingLoggerProvider Logs { get; }

    /// <summary>Resend as the real client reaches it, with every send recorded.</summary>
    internal ScriptedResendHandler Resend { get; }

    /// <summary>The host's container.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>Starts the router against <see cref="SyntheticAuthenticationEvents"/> and an accepting Resend.</summary>
    /// <param name="settings">Laid over the tenant's and Resend's settings.</param>
    /// <param name="environmentName">Production unless named.</param>
    /// <param name="configure">Runs last, before the host is built.</param>
    /// <exception cref="Microsoft.Extensions.Options.OptionsValidationException">The settings are incomplete.</exception>
    internal static async Task<EntraMailRouterHost> StartAsync(
        IDictionary<string, string?>? settings = null,
        ScriptedResendHandler? resend = null,
        string? environmentName = null,
        Action<WebApplicationBuilder>? configure = null)
    {
        var logs = new CapturingLoggerProvider();
        resend ??= ScriptedResendHandler.Accepting();
        var app = Build(
            settings ?? SyntheticAuthenticationEvents.Settings(),
            resend,
            environmentName ?? Environments.Production,
            logs,
            configure);

        try
        {
            await app.StartAsync(TestContext.Current.CancellationToken);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return new EntraMailRouterHost(app, logs, resend);
    }

    /// <summary>Posts a callout body, with a bearer token where one is given.</summary>
    internal async Task<HttpResponseMessage> PostCalloutAsync(string body, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, OtpSendEndpoints.Route)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Posts a callout the service sent, from our tenant, and returns its status.</summary>
    internal async Task<HttpStatusCode> PostAcceptedCalloutAsync(string body)
    {
        using var response = await PostCalloutAsync(body, SyntheticAuthenticationEvents.ServiceToken());
        return response.StatusCode;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    private static WebApplication Build(
        IDictionary<string, string?> settings,
        ScriptedResendHandler resend,
        string environmentName,
        CapturingLoggerProvider logs,
        Action<WebApplicationBuilder>? configure)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environmentName });

        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(ResendSettings);
        builder.Configuration.AddInMemoryCollection(settings);

        builder.AddEntraMailRouter();
        CaptureEveryLine(builder, logs);
        TrustTheSyntheticTenant(builder.Services);
        builder.Services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => resend));
        configure?.Invoke(builder);

        var app = builder.Build();
        app.UseEntraMailRouter();
        return app;
    }

    // Every level of every category, so a framework line that carried the body would be caught too. Only
    // the console goes: Sentry's provider stays, so its breadcrumbs are the ones a deployed router records.
    private static void CaptureEveryLine(WebApplicationBuilder builder, CapturingLoggerProvider logs)
    {
        builder.Services.Remove(
            builder.Services.Single(service => service.ImplementationType == typeof(ConsoleLoggerProvider)));
        builder.Logging.AddProvider(logs);
        builder.Logging.AddFilter<CapturingLoggerProvider>(category: null, LogLevel.Trace);
    }

    // After the scheme: Microsoft.Identity.Web supplies its own ConfigurationManager, so replacing it is the only seam.
    private static void TrustTheSyntheticTenant(IServiceCollection services) =>
        services.PostConfigure<JwtBearerOptions>(
            AuthenticationEventsCaller.Scheme,
            options =>
            {
                options.ConfigurationManager = SyntheticAuthenticationEvents.Tenant.DocumentFor(options.Authority);

                // AadIssuerValidator cannot reach an invented tenant; an exact issuer is the same check.
                options.TokenValidationParameters.IssuerValidator = null;
                options.TokenValidationParameters.ValidIssuer = SyntheticAuthenticationEvents.Tenant.Issuer;
            });
}
