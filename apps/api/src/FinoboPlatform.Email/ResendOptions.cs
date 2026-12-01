using FinoboPlatform.Core;
using FinoboPlatform.Core.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace FinoboPlatform.Email;

/// <summary>The <c>Resend</c> configuration section; the key arrives as <c>Resend__ApiKey</c>.</summary>
public sealed class ResendOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Resend";

    /// <summary>The <c>Resend</c> section as configured; the host decides <see cref="LogWhenUnconfigured"/>.</summary>
    /// <param name="defaultTimeout">The host's <see cref="Timeout"/> where the section sets none; the API's when omitted.</param>
    public static ResendOptions From(IConfiguration configuration, TimeSpan? defaultTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var options = new ResendOptions { Timeout = defaultTimeout ?? Timeouts.ResendEmailSend };
        configuration.GetSection(SectionName).Bind(options);

        return options;
    }

    /// <summary>The Resend API key, presented as the SDK's bearer token.</summary>
    public string? ApiKey { get; set; }

    /// <summary>The verified address each kind of mail is sent from, bound from <c>Resend:Senders:{kind}</c>.</summary>
    public IDictionary<EmailKind, string> Senders { get; } = new Dictionary<EmailKind, string>();

    /// <summary>How long one send may take, so a stalled provider cannot hold the request open.</summary>
    public TimeSpan Timeout { get; set; } = Timeouts.ResendEmailSend;

    /// <summary>With no API key, whether to log the message rather than fail closed; set from the host's environment.</summary>
    public bool LogWhenUnconfigured { get; set; }

    /// <summary>Whether the API key and an address for every kind of mail are all present.</summary>
    public bool IsConfigured => !MissingKeys().Any();

    /// <summary>Whether an API key is present, which makes every sender address required.</summary>
    internal bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>The configuration key holding the address <paramref name="kind"/>'s mail is sent from.</summary>
    public static string SenderKey(EmailKind kind) => Key($"{nameof(Senders)}:{kind}");

    /// <summary>Throws unless <see cref="IsConfigured"/>.</summary>
    /// <exception cref="OptionsValidationException">Names every missing key, never a value.</exception>
    public void ThrowUnlessConfigured()
    {
        if (!IsConfigured)
        {
            throw new OptionsValidationException(
                SectionName,
                typeof(ResendOptions),
                [.. MissingKeys().Select(key => $"{key} is required.")]);
        }
    }

    // Iterates the enum, so a kind added later without an address fails the check.
    private IEnumerable<string> MissingKeys()
    {
        if (!HasApiKey)
        {
            yield return Key(nameof(ApiKey));
        }

        foreach (var kind in Enum.GetValues<EmailKind>().Where(kind => !HasAddress(kind)))
        {
            yield return SenderKey(kind);
        }
    }

    private bool HasAddress(EmailKind kind) =>
        Senders.TryGetValue(kind, out var address) && !string.IsNullOrWhiteSpace(address);

    private static string Key(string name) => $"{SectionName}:{name}";
}
