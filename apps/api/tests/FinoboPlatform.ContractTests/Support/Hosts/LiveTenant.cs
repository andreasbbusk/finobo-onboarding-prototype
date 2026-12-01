using FinoboPlatform.Infrastructure.Identity;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The dev tenant's configuration, overridable from the environment; opt-in via <c>FINOBO_ENTRA_LIVE</c>.</summary>
public static class LiveTenant
{
    /// <summary>The variable that opts a run in.</summary>
    internal const string Switch = "FINOBO_ENTRA_LIVE";

    /// <summary>Where the certificate is read from when the environment names no vault.</summary>
    private const string DefaultVault = "https://kv-dev-plat-finobo.vault.azure.net/";

    /// <summary>The variable naming the mailbox a real one-time code can be read out of.</summary>
    internal const string MailboxSwitch = "FINOBO_ENTRA_LIVE_MAILBOX";

    /// <summary>The variable naming the file the orchestrator writes that code into.</summary>
    internal const string CodeFileSwitch = "FINOBO_ENTRA_LIVE_CODE_FILE";

    /// <summary>Whether this run was opted in; xunit reads it to skip the live tests.</summary>
    public static bool Enabled =>
        string.Equals(Environment.GetEnvironmentVariable(Switch), "1", StringComparison.Ordinal);

    /// <summary>Whether a person is relaying mailed codes. See <c>docs/api/shared/entra.md</c>.</summary>
    public static bool MailboxEnabled => Enabled && Mailbox is not null && CodeFile is not null;

    /// <summary>The address a real code is mailed to, or null where this run named none.</summary>
    internal static string? Mailbox => Value(MailboxSwitch);

    /// <summary>The file the code is handed over in, or null where this run named none.</summary>
    internal static string? CodeFile => Value(CodeFileSwitch);

    /// <summary>The vault the Graph certificate is read from.</summary>
    internal static Uri Vault => new(Value("FINOBO_ENTRA_VAULT") ?? DefaultVault);

    /// <summary>The certificate's vault name, which is also its configuration key.</summary>
    internal const string CertificateName = "Entra--Customers--GraphCertificate";

    /// <summary>The dev tenant, with the certificate the caller read out of the vault.</summary>
    internal static EntraOptions Options(string certificate) => new()
    {
        Instance = Value("FINOBO_ENTRA_INSTANCE") ?? "https://finobocustomersdev.ciamlogin.com/",
        TenantId = Value("FINOBO_ENTRA_TENANT_ID") ?? "79ec13bb-1404-4534-974b-c2770957ec00",
        ClientId = Value("FINOBO_ENTRA_CLIENT_ID") ?? "7f8ceb95-16e8-45b3-9328-e78980664fe6",
        Domain = Value("FINOBO_ENTRA_DOMAIN") ?? "finobocustomersdev.onmicrosoft.com",
        NativeClientId = Value("FINOBO_ENTRA_NATIVE_CLIENT_ID") ?? "07f4d424-3dd5-48ca-ba7b-61ef2764fa3a",
        GraphCertificate = certificate,
    };

    /// <summary>The same tenant as configuration, for a host that binds the section.</summary>
    internal static IEnumerable<KeyValuePair<string, string?>> Settings(string certificate)
    {
        var options = Options(certificate);

        return
        [
            new($"{EntraOptions.CustomersSectionName}:Instance", options.Instance),
            new($"{EntraOptions.CustomersSectionName}:TenantId", options.TenantId),
            new($"{EntraOptions.CustomersSectionName}:ClientId", options.ClientId),
            new($"{EntraOptions.CustomersSectionName}:Domain", options.Domain),
            new($"{EntraOptions.CustomersSectionName}:NativeClientId", options.NativeClientId),
            new($"{EntraOptions.CustomersSectionName}:GraphCertificate", options.GraphCertificate),
        ];
    }

    private static string? Value(string name) =>
        Environment.GetEnvironmentVariable(name)?.Trim() is { Length: > 0 } value ? value : null;
}
