using Azure.Core;
using Azure.Identity;
using Npgsql;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Where an external run connects and which identity each login is, read from the environment.</summary>
/// <param name="Host">The server, optionally <c>host:port</c>.</param>
/// <param name="Administrator">The login the schema runner and every DDL statement run as.</param>
/// <param name="Application">The login the product's own connections use.</param>
/// <param name="SslMode">Full verification wherever a real token is presented.</param>
internal sealed record ExternalServerSettings(
    string Host,
    ExternalLogin Administrator,
    ExternalLogin Application,
    SslMode SslMode)
{
    private const string AdministratorPrincipalVariable = "FINOBO_HARNESS_ADMIN_PRINCIPAL";

    private const string AdministratorClientIdVariable = "FINOBO_HARNESS_ADMIN_CLIENT_ID";

    private const string ApplicationPrincipalVariable = "FINOBO_HARNESS_APP_PRINCIPAL";

    private const string ApplicationClientIdVariable = "FINOBO_HARNESS_APP_CLIENT_ID";

    /// <summary>A password in place of both tokens, for rehearsing against a local Postgres; Azure accepts none.</summary>
    internal const string RehearsalPasswordVariable = "FINOBO_HARNESS_REHEARSAL_PASSWORD";

    /// <summary>One line naming the server, the logins and the TLS mode, for the run's output.</summary>
    internal string Description =>
        SslMode is SslMode.VerifyFull
            ? $"external server {Host}, token logins {Administrator.Principal} and {Application.Principal}, TLS {SslMode}"
            : $"external server {Host}, rehearsal password for {Administrator.Principal} and {Application.Principal}, TLS {SslMode}";

    /// <summary>Reads one configuration source; <see cref="HarnessTarget"/> passes the environment.</summary>
    /// <param name="read">Answers a variable's value, or null where it is unset.</param>
    /// <returns>Null when <see cref="HarnessTarget.ServerVariable"/> is unset.</returns>
    /// <exception cref="InvalidOperationException">A login is missing, or a rehearsal password targets a remote host.</exception>
    internal static ExternalServerSettings? From(Func<string, string?> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        var host = Configured(read, HarnessTarget.ServerVariable);
        if (host is null)
        {
            return null;
        }

        var rehearsalPassword = Configured(read, RehearsalPasswordVariable);
        if (rehearsalPassword is not null && !LoopbackHost.Is(host))
        {
            // The password path drops TLS to Prefer, which is only harmless on this machine.
            throw new InvalidOperationException(
                $"{RehearsalPasswordVariable} is accepted only for a loopback host, and {HarnessTarget.ServerVariable} is '{host}'.");
        }

        return new ExternalServerSettings(
            host,
            Login(read, AdministratorPrincipalVariable, AdministratorClientIdVariable, rehearsalPassword),
            Login(read, ApplicationPrincipalVariable, ApplicationClientIdVariable, rehearsalPassword),
            rehearsalPassword is null ? SslMode.VerifyFull : SslMode.Prefer);
    }

    private static ExternalLogin Login(
        Func<string, string?> read,
        string principalVariable,
        string clientIdVariable,
        string? rehearsalPassword)
    {
        var principal = Required(read, principalVariable);

        TokenCredential credential = rehearsalPassword is null
            ? new ManagedIdentityCredential(
                ManagedIdentityId.FromUserAssignedClientId(Required(read, clientIdVariable)))
            : new RehearsalPasswordCredential(rehearsalPassword);

        return new ExternalLogin(principal, credential);
    }

    private static string Required(Func<string, string?> read, string variable) =>
        Configured(read, variable)
        ?? throw new InvalidOperationException(
            $"{HarnessTarget.ServerVariable} names an external server, so {variable} has to be set too.");

    private static string? Configured(Func<string, string?> read, string variable) =>
        read(variable)?.Trim() is { Length: > 0 } value ? value : null;
}
