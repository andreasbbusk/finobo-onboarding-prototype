using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Infrastructure.Identity;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.ODataErrors;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>What the live tests need that the product does not do: the vault read and account creation.</summary>
internal static class LiveDirectory
{
    /// <summary>Carried by every account these tests create, so a leak is greppable.</summary>
    internal const string AccountPrefix = "live-";

    /// <summary>The display name every account these tests create carries.</summary>
    internal const string AccountDisplayName = "Live test";

    /// <summary>How old an account has to be before the sweep reads it as a run that died.</summary>
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromHours(1);

    /// <summary>How long a write to an account may take to read back on a direct read.</summary>
    private static readonly TimeSpan ReadBackWindow = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan BetweenReads = TimeSpan.FromSeconds(2);

    /// <summary>The age bound keeps a running mailbox test's account out of the sweep; no creation time means keep.</summary>
    internal static bool LeftBehind(DateTimeOffset? createdAt, DateTimeOffset now) =>
        createdAt is { } created && now - created >= StaleAfter;

    /// <summary>Deletes the accounts a run that died before its <c>finally</c> left at the tenant.</summary>
    /// <returns>How many it deleted; no address, per D144.</returns>
    internal static async Task<int> SweepAsync(
        GraphServiceClient graph,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);

        // Best effort: a refusal here must not fail the test that happens to run first.
        try
        {
            var listed = await ListedAsync(graph, cancellationToken);

            return await DeletedAsync(graph, Stale(listed, now), cancellationToken);
        }
        catch (ODataError)
        {
            return 0;
        }
    }

    /// <summary>One page is enough: the next run sees the rest.</summary>
    private static async Task<IEnumerable<User>?> ListedAsync(
        GraphServiceClient graph,
        CancellationToken cancellationToken)
    {
        var found = await graph.Users
            .GetAsync(
                request =>
                {
                    request.QueryParameters.Filter = $"startswith(displayName,'{AccountDisplayName}')";
                    request.QueryParameters.Select = ["id", "createdDateTime", "mailNickname"];
                    request.QueryParameters.Top = 100;
                },
                cancellationToken);

        return found?.Value;
    }

    /// <summary>Deletes each account, stepping over the ones already gone.</summary>
    /// <returns>How many deletes the directory accepted.</returns>
    private static async Task<int> DeletedAsync(
        GraphServiceClient graph,
        IEnumerable<string> ids,
        CancellationToken cancellationToken)
    {
        var deleted = 0;

        foreach (var id in ids)
        {
            // Per account: the filter index still lists accounts that already 404, and stopping
            // at one would leave a real orphan behind it.
            try
            {
                await graph.Users[id].DeleteAsync(cancellationToken: cancellationToken);
                deleted++;
            }
            catch (ODataError)
            {
                continue;
            }
        }

        return deleted;
    }

    /// <summary>The ids of the listed accounts this sweep is allowed to take.</summary>
    private static IEnumerable<string> Stale(IEnumerable<User>? listed, DateTimeOffset now) =>
        (listed ?? [])
            .Where(user =>
                user.MailNickname?.StartsWith(AccountPrefix, StringComparison.Ordinal) == true
                && LeftBehind(user.CreatedDateTime, now))
            .Select(user => user.Id)
            .OfType<string>();

    /// <summary>Reads the Graph certificate the way the platform's configuration provider does.</summary>
    internal static async Task<string> CertificateAsync(CancellationToken cancellationToken)
    {
        var secrets = new SecretClient(LiveTenant.Vault, new DefaultAzureCredential());
        var secret = await secrets
            .GetSecretAsync(LiveTenant.CertificateName, cancellationToken: cancellationToken);

        return secret.Value.Value;
    }

    /// <summary>An app-only Graph client on the same certificate the API authenticates with.</summary>
    internal static GraphServiceClient GraphFor(string certificate)
    {
        var options = LiveTenant.Options(certificate);

        // Not disposed: the credential signs with it on every token acquisition.
        var loaded = X509CertificateLoader.LoadPkcs12(
            Convert.FromBase64String(certificate),
            password: null,
            X509KeyStorageFlags.EphemeralKeySet);

        return new GraphServiceClient(
            new ClientCertificateCredential(options.TenantId, options.ClientId, loaded),
            ["https://graph.microsoft.com/.default"]);
    }

    /// <summary>Creates a throwaway customer with a known password and no forced change.</summary>
    /// <returns>Its object id and the address it signs in with.</returns>
    internal static async Task<(Guid AccountId, string Address)> CreateAsync(
        GraphServiceClient graph,
        string domain,
        string password,
        CancellationToken cancellationToken)
    {
        var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        var address = $"{AccountPrefix}{stamp}@{domain}";

        return (await CreateForAsync(graph, domain, address, password, cancellationToken), address);
    }

    /// <summary>The same, on an address the caller names.</summary>
    /// <returns>Its object id.</returns>
    internal static async Task<Guid> CreateForAsync(
        GraphServiceClient graph,
        string domain,
        string address,
        string password,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);

        var created = await graph.Users.PostAsync(
            new User
            {
                AccountEnabled = true,
                DisplayName = $"Live test {stamp}",
                MailNickname = $"{AccountPrefix}{stamp}",
                Identities =
                [
                    new ObjectIdentity
                    {
                        SignInType = "emailAddress",
                        Issuer = domain,
                        IssuerAssignedId = address,
                    },
                ],
                PasswordProfile = new PasswordProfile
                {
                    Password = password,
                    ForceChangePasswordNextSignIn = false,
                },
                PasswordPolicies = "DisablePasswordExpiration",
            },
            cancellationToken: cancellationToken);

        return Guid.Parse(created!.Id!);
    }

    /// <summary>Polls until the account's email identity reads back as <paramref name="address"/>.</summary>
    /// <returns><see langword="false"/> if it never does within the window.</returns>
    internal static async Task<bool> SignsInWithAsync(
        GraphServiceClient graph,
        Guid accountId,
        string address,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);

        return await Polling.UntilAsync(
            async () => (await SignInAddressesAsync(graph, accountId, cancellationToken))
                .Contains(address, StringComparer.OrdinalIgnoreCase),
            signsIn => signsIn,
            ReadBackWindow,
            BetweenReads,
            cancellationToken);
    }

    /// <summary>Polls until the account's email identities stop carrying <paramref name="address"/>.</summary>
    /// <returns><see langword="false"/> if it is still there when the window closes.</returns>
    internal static async Task<bool> StopsListingAsync(
        GraphServiceClient graph,
        Guid accountId,
        string address,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);

        return await Polling.UntilAsync(
            async () => !(await SignInAddressesAsync(graph, accountId, cancellationToken))
                .Contains(address, StringComparer.OrdinalIgnoreCase),
            stopped => stopped,
            ReadBackWindow,
            BetweenReads,
            cancellationToken);
    }

    /// <summary>Waits for given name, surname and display name to read back as <paramref name="name"/>.</summary>
    /// <returns><see langword="false"/> if any still differs when the window closes.</returns>
    internal static async Task<bool> NamedAsync(
        GraphServiceClient graph,
        Guid accountId,
        AccountName name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(name);

        var deadline = DateTimeOffset.UtcNow + ReadBackWindow;

        do
        {
            var user = await graph.Users[accountId.ToString()].GetAsync(
                request => request.QueryParameters.Select = ["givenName", "surname", "displayName"],
                cancellationToken);

            if (user?.GivenName == name.GivenName
                && user.Surname == name.Surname
                && user.DisplayName == name.DisplayName)
            {
                return true;
            }

            await Task.Delay(BetweenReads, cancellationToken);
        }
        while (DateTimeOffset.UtcNow < deadline);

        return false;
    }

    /// <summary>The addresses the account currently signs in with, read once.</summary>
    internal static async Task<IReadOnlyList<string>> SignInAddressesAsync(
        GraphServiceClient graph,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var user = await graph.Users[accountId.ToString()]
            .GetAsync(request => request.QueryParameters.Select = ["identities"], cancellationToken);

        return
        [
            .. (user?.Identities ?? [])
                .Where(identity => string.Equals(identity.SignInType, "emailAddress", StringComparison.Ordinal))
                .Select(identity => identity.IssuerAssignedId)
                .OfType<string>(),
        ];
    }

    /// <summary>The account the tenant holds for the address as a sign-in identity; the index lags the write.</summary>
    /// <returns>Null where the index holds no account for it yet.</returns>
    // The filter needs both `issuerAssignedId` and `issuer`, and exactly one advanced-query
    // opt-in: `$count` with the header is a 400, and neither silently answers an empty page.
    internal static async Task<Guid?> AccountForAsync(
        GraphServiceClient graph,
        string domain,
        string address,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var found = await graph.Users
            .GetAsync(
                request =>
                {
                    request.QueryParameters.Filter = GraphIdentityFilter.For(address, domain);
                    request.QueryParameters.Select = ["id"];
                    request.Headers.Add("ConsistencyLevel", "eventual");
                },
                cancellationToken);

        return found?.Value is [{ Id: { } id }, ..] ? Guid.Parse(id) : null;
    }

    /// <summary>Waits for the identity filter index, which converges later than a direct read.</summary>
    /// <returns>Its object id, or <see langword="null"/> where nothing answers before the window closes.</returns>
    internal static async Task<Guid?> AccountAppearsForAsync(
        GraphServiceClient graph,
        string domain,
        string address,
        CancellationToken cancellationToken)
    {
        return await Polling.UntilAsync(
            () => AccountForAsync(graph, domain, address, cancellationToken),
            found => found is not null,
            TimeSpan.FromMinutes(2),
            BetweenReads,
            cancellationToken);
    }

    /// <summary>Waits for the directory to stop answering for the account, since a deleted one stays readable briefly.</summary>
    /// <returns><see langword="false"/> where it is still readable when the window closes.</returns>
    internal static async Task<bool> GoneAsync(
        GraphServiceClient graph,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);

        return await Polling.UntilAsync(
            () => AnswersNotFoundAsync(graph, accountId, cancellationToken),
            gone => gone,
            ReadBackWindow,
            BetweenReads,
            cancellationToken);
    }

    /// <summary>One read of the account; only a 404 counts as gone, and any other refusal throws.</summary>
    private static async Task<bool> AnswersNotFoundAsync(
        GraphServiceClient graph,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        try
        {
            await graph.Users[accountId.ToString()].GetAsync(cancellationToken: cancellationToken);

            return false;
        }
        catch (ODataError refused) when (refused.ResponseStatusCode == 404)
        {
            return true;
        }
    }
}
