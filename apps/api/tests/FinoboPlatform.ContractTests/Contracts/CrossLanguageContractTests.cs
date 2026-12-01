using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Telemetry;
using Xunit;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.ContractTests.Contracts;

/// <summary>
/// Constants this backend shares with TypeScript that no compiler checks: drift is
/// silent, a renamed header stops proving anything and a renamed analytics event breaks
/// a funnel nobody is watching. Two — the analytics event names and the rate limits —
/// have no TypeScript side left and are golden pins instead; every other test here
/// reads a live file under <c>packages/api-contracts</c> or
/// <c>apps/api/openapi.json</c>.
/// </summary>
public sealed class CrossLanguageContractTests
{
    [Theory]
    [InlineData("CLIENT_IP_HEADER", PlatformHeaders.ClientIp)]
    [InlineData("PROXY_SECRET_HEADER", PlatformHeaders.ProxySecret)]
    [InlineData("POSTHOG_DISTINCT_ID_HEADER", PlatformHeaders.PosthogDistinctId)]
    [InlineData("POSTHOG_SESSION_ID_HEADER", PlatformHeaders.PosthogSessionId)]
    public void Matches_the_header_name_the_web_tier_sends(string exportName, string value)
    {
        var declared = RepositorySources.Read(RepositorySources.SharedHeaders);

        Assert.Contains($"export const {exportName} = '{value}'", declared, StringComparison.Ordinal);
    }

    [Fact]
    public void Carries_exactly_the_analytics_event_names_the_dashboards_are_built_on()
    {
        var pinned = new HashSet<string>(StringComparer.Ordinal)
        {
            "auth_signed_up",
            "auth_logged_in",
            "onboarding_lead_submitted_initial",
            "onboarding_lead_submitted_full",
            "onboarding_account_created",
            "calculator_meeting_booked",
            "calculator_meeting_booking_failed",
            "calculator_economic_check_accepted",
            "calculator_economic_check_declined",
        };

        Assert.Equal(pinned, EmittableEventNames());
    }

    [Fact]
    public void Carries_exactly_the_error_codes_the_contract_declares()
    {
        var declared = Matches(RepositorySources.ApiErrorCodes, @"^\s+'(?<code>[a-z_]+)',$")
            .Select(match => match.Groups["code"].Value)
            .ToHashSet(StringComparer.Ordinal);

        var ported = Enum.GetValues<ApiErrorCode>()
            .Select(code => code.WireValue())
            .ToHashSet(StringComparer.Ordinal);

        Assert.Equal(declared, ported);
    }

    [Fact]
    public void Enforces_exactly_the_reviewed_rate_limits()
    {
        var pinned = new Dictionary<string, (int Max, TimeSpan Window, RateLimitKey Key, int? IpMax)>(StringComparer.Ordinal)
        {
            ["addressSearch"] = (60, TimeSpan.FromMinutes(1), RateLimitKey.ClientIp, null),
            ["addressEnrich"] = (15, TimeSpan.FromMinutes(1), RateLimitKey.ClientIp, null),
            ["createAccount"] = (10, TimeSpan.FromMinutes(15), RateLimitKey.PhoneVerifiedProof, 100),
            ["onboardingCalculation"] = (10, TimeSpan.FromMinutes(15), RateLimitKey.PhoneVerifiedProof, 100),
            ["economicCheck"] = (10, TimeSpan.FromMinutes(15), RateLimitKey.PhoneVerifiedProof, 100),
            ["otpSend"] = (15, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["otpVerify"] = (30, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["login"] = (20, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["signup"] = (15, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["forgotPassword"] = (5, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["confirmSignUp"] = (20, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["confirmPasswordReset"] = (20, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["confirmAccount"] = (20, TimeSpan.FromMinutes(15), RateLimitKey.PhoneVerifiedProof, 200),
            ["householdInviteResolve"] = (60, TimeSpan.FromMinutes(1), RateLimitKey.ClientIp, null),
            ["householdInviteSend"] = (5, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["verifyEmail"] = (5, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["updateEmail"] = (5, TimeSpan.FromMinutes(15), RateLimitKey.Account, null),
            ["updatePhone"] = (5, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["confirmEmailChange"] = (20, TimeSpan.FromMinutes(15), RateLimitKey.Account, null),
            ["confirmPhoneChange"] = (20, TimeSpan.FromMinutes(15), RateLimitKey.ClientIp, null),
            ["submitLead"] = (5, TimeSpan.FromMinutes(1), RateLimitKey.ClientIp, null),
            ["listBanks"] = (40, TimeSpan.FromMinutes(1), RateLimitKey.ClientIp, null),
            ["estimateFixedExpenses"] = (40, TimeSpan.FromMinutes(1), RateLimitKey.ClientIp, null),
            ["meetingSlots"] = (40, TimeSpan.FromMinutes(1), RateLimitKey.ClientIp, null),
            ["bookMeeting"] = (5, TimeSpan.FromHours(1), RateLimitKey.PhoneVerifiedProof, 50),
            ["refinancingCalculator"] = (20, TimeSpan.FromMinutes(15), RateLimitKey.Account, null),
        };

        var enforced = RateLimits.All.ToDictionary(
            policy => policy.Name,
            policy => (Max: policy.PermitLimit, Window: policy.Window, policy.Key, IpMax: policy.IpPermitLimit),
            StringComparer.Ordinal);

        Assert.Equal(pinned, enforced);
    }

    [Fact]
    public void Bounds_the_enrichment_blob_at_the_size_the_overlay_bounds_it_at()
    {
        // Derived from the C# constant rather than restated, so that changing that constant is
        // what fails this. The trailing newline is part of the needle: without it the substring
        // match also accepts a longer number that merely starts with this one, so an overlay
        // of 32_7680 would satisfy a C# cap of 32_768.
        var cap = EnrichedPropertyRules.EnrichmentDataMaxJsonLength
            .ToString("#,##0", CultureInfo.InvariantCulture)
            .Replace(",", "_", StringComparison.Ordinal);
        var declaration = $"export const ENRICHMENT_DATA_MAX_JSON_LENGTH = {cap}\n";

        Assert.Contains(
            declaration,
            RepositorySources.Read(RepositorySources.ContractOverlays).ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_each_loan_category_where_the_contract_export_limits_it()
    {
        var enforced = LoanLimitTable(LoanFieldRules.MaxLoansByCategory
            .Select(limit => (limit.Key, limit.Value.ToString(CultureInfo.InvariantCulture))));
        var exported = LoanLimitTable(Matches(RepositorySources.GeneratedLoanLimits, @"^\s+(?<category>[a-z]+): (?<limit>\d+),$")
            .Select(match => (match.Groups["category"].Value, match.Groups["limit"].Value)));

        Assert.True(
            exported == enforced,
            $"Run `pnpm --filter @finobo/api-contracts generate`.\nLoanFieldRules:\n{enforced}\ngenerated/loan-limits.ts:\n{exported}");
    }

    // Nothing else fails if the client drifts: the revoke lands for a password never set.
    [Theory]
    [InlineData("PASSWORD_MIN_LENGTH", AuthFieldRules.PasswordMinimumLength)]
    [InlineData("PASSWORD_MAX_LENGTH", AuthFieldRules.PasswordMaximumLength)]
    [InlineData("PASSWORD_CHARACTER_CLASSES", AuthFieldRules.PasswordCharacterClasses)]
    public void Bounds_a_password_where_both_contract_halves_bound_it(string exportName, int value)
    {
        var declared = RepositorySources.Read(RepositorySources.PasswordPolicy).ReplaceLineEndings("\n");

        // The newline stops 256 matching a needle for 25.
        Assert.Contains(
            string.Create(CultureInfo.InvariantCulture, $"export const {exportName} = {value}\n"),
            declared,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Spells_the_password_symbol_class_and_its_refusal_key_the_way_the_contract_does()
    {
        Assert.Equal(
            AuthFieldRules.PasswordSymbols,
            DeclaredString(RepositorySources.PasswordPolicy, "PASSWORD_SYMBOLS"));
        Assert.Equal(
            AuthFieldRules.PasswordPolicyMessage,
            DeclaredString(RepositorySources.PasswordPolicy, "PASSWORD_POLICY_MESSAGE"));
    }

    [Fact]
    public void Spells_the_danish_phone_pattern_exactly_as_the_contract_does()
    {
        var declared = RepositorySources.Read(RepositorySources.DanishPhone);

        Assert.Contains(
            $"export const DANISH_PHONE_E164_REGEX = /{DanishPhone.E164Pattern}/",
            declared,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Spells_the_email_pattern_exactly_as_zod_does()
    {
        var declared = RepositorySources.Read(RepositorySources.ZodEmailPattern)
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.Contains(
            $"/{CoreContracts.Email.Pattern}/",
            declared,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("aase@finobo.dk", true)]
    [InlineData("a.b+tag@sub.example.co.uk", true)]
    [InlineData("x@y.io", true)]
    [InlineData("a@b", false)]
    [InlineData("a@b.dk.", false)]
    [InlineData("nope", false)]
    [InlineData(".a@b.dk", false)]
    [InlineData("a..b@c.dk", false)]
    [InlineData("a@b.d", false)]
    [InlineData("a@-b.dk", false)]
    [InlineData(" a@b.dk", false)]
    [InlineData("a@b.dk ", false)]
    public void Accepts_and_rejects_exactly_the_addresses_zod_does(string email, bool accepted) =>
        Assert.Equal(accepted, MatchesContractEmail(email));

    [Fact]
    public void Accepts_and_rejects_exactly_what_the_contract_suite_does()
    {
        var cases = RepositorySources.Read(RepositorySources.DanishPhoneCases);
        var accepted = PhoneCases(cases, @"it\.each\(\[(?<items>[^\]]*)\]\)\('accepts", "'(?<value>[^']*)'");
        var rejected = PhoneCases(cases, @"it\.each\(\[(?<items>[\s\S]*?)\]\)\('rejects", @"\['(?<value>[^']*)'");

        Assert.NotEmpty(accepted);
        Assert.NotEmpty(rejected);

        Assert.All(accepted, phone => Assert.True(MatchesDanishPhone(phone), $"'{phone}' should be accepted."));
        Assert.All(rejected, phone => Assert.False(MatchesDanishPhone(phone), $"'{phone}' should be rejected."));
    }

    [Theory]
    [InlineData(" +4522334455 ", true)]
    [InlineData("\t+4522334455\n", true)]
    [InlineData("+4522334455 ", true)]
    [InlineData(" +4522334455", true)]
    [InlineData("+45 22334455", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void Agrees_with_zod_on_the_whitespace_both_runtimes_trim(string phone, bool accepted) =>
        Assert.Equal(accepted, MatchesDanishPhone(phone));

    [Fact]
    public void Rejects_the_one_trimmed_code_point_dotnet_does_not_trim() =>
        Assert.False(MatchesDanishPhone("\uFEFF+4522334455"));

    /// <summary>The Danish-phone decision, exactly as a request DTO makes it.</summary>
    private static bool MatchesDanishPhone(string phone) =>
        Regex.IsMatch(phone.Trim(), DanishPhone.E164Pattern, RegexOptions.None, TimeSpan.FromSeconds(5));

    /// <summary>
    /// The email decision, exactly as a request DTO makes it — through the attribute
    /// rather than <see cref="Regex.IsMatch(string, string)"/>, since the attribute is
    /// what runs and it requires the match to span the whole value, keeping a trailing
    /// newline a rejection where .NET's <c>$</c> alone would accept one.
    /// </summary>
    private static bool MatchesContractEmail(string email) =>
        new RegularExpressionAttribute(CoreContracts.Email.Pattern) { MatchTimeoutInMilliseconds = 5000 }.IsValid(email);

    /// <summary>The phone literals inside one <c>it.each</c> block.</summary>
    private static IReadOnlyList<string> PhoneCases(string source, string block, string item)
    {
        var items = Regex.Match(source, block, RegexOptions.None, TimeSpan.FromSeconds(5))
            .Groups["items"].Value;

        return
        [
            .. Regex.Matches(items, item, RegexOptions.None, TimeSpan.FromSeconds(5))
                .Select(match => match.Groups["value"].Value)
        ];
    }

    /// <summary>The value of one <c>export const</c> string, whichever quote it uses.</summary>
    private static string DeclaredString(string repositoryRelativePath, string exportName)
    {
        var declaration = Regex.Match(
            RepositorySources.Read(repositoryRelativePath),
            $@"export const {exportName} = (?<quote>['""])(?<literal>(?:\\.|(?!\k<quote>).)*)\k<quote>",
            RegexOptions.None,
            TimeSpan.FromSeconds(5));

        Assert.True(declaration.Success, $"{repositoryRelativePath} declares no string {exportName}.");

        return Unescaped(declaration.Groups["literal"].Value, exportName);
    }

    /// <summary>A TypeScript literal's characters, so Prettier's quote choice does not matter.</summary>
    private static string Unescaped(string literal, string exportName)
    {
        var characters = new StringBuilder(literal.Length);

        for (var index = 0; index < literal.Length; index++)
        {
            if (literal[index] != '\\')
            {
                characters.Append(literal[index]);
                continue;
            }

            index++;
            Assert.True(index < literal.Length, $"{exportName} ends in a lone backslash.");
            Assert.True(
                literal[index] is '\'' or '"' or '\\',
                $@"{exportName} carries the escape \{literal[index]}, which this does not resolve.");
            characters.Append(literal[index]);
        }

        return characters.ToString();
    }

    /// <summary>One <c>category=limit</c> line per category, sorted, so a failure shows the whole table.</summary>
    private static string LoanLimitTable(IEnumerable<(string Category, string Limit)> limits) =>
        string.Join('\n', limits
            .OrderBy(limit => limit.Category, StringComparer.Ordinal)
            .Select(limit => $"{limit.Category}={limit.Limit}"));

    private static MatchCollection Matches(string source, string pattern) =>
        Regex.Matches(
            RepositorySources.Read(source),
            pattern,
            RegexOptions.Multiline,
            TimeSpan.FromSeconds(5));

    /// <summary>Every event name <see cref="AnalyticsEvent"/> declares.</summary>
    private static HashSet<string> EmittableEventNames() =>
        typeof(AnalyticsEvent)
            .GetFields()
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);
}
