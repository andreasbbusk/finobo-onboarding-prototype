using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// Gives a policy-less table one row as <c>service_role</c> and answers its id: a row it writes, or one the
/// schema script seeded where <c>service_role</c> may only read the table.
/// </summary>
internal delegate Task<Guid> SeedPolicylessRow(
    PlatformDbContext db,
    PlatformPerson person,
    CancellationToken cancellationToken);

/// <summary>Counts that row, so "denied" can be told apart from "not there".</summary>
internal delegate Task<int> CountPolicylessRow(
    PlatformDbContext db,
    Guid rowId,
    CancellationToken cancellationToken);

/// <summary>
/// The <c>platform</c> tables with no policy beyond the backend one, each with its reason, so
/// another fails until someone writes down why. Forced RLS keeps every other role out, the owner too.
/// </summary>
internal static class PolicylessTables
{
    /// <summary>
    /// Distinct from the <c>v01-01-2099</c> that <see cref="PlatformRoundTripTests.Consent_policy_version_round_trips"/>
    /// writes, because the table is unique on <c>policy_version</c> and on <c>effective_from</c>.
    /// </summary>
    private const string ScheduledPolicyVersion = "v02-02-2098";

    /// <summary>Far enough out that it never becomes the version
    /// <c>get_current_consent_policy_version()</c> serves.</summary>
    private static readonly DateTime ScheduledEffectiveFrom = new(2098, 2, 2, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>A day the schema script seeds.</summary>
    private static readonly DateOnly SeededClosedDay = new(2026, 12, 24);

    /// <summary>The tables, keyed by name, each with its deny note and probe.</summary>
    internal static IReadOnlyDictionary<string, PolicylessTable> DenyNotes { get; } =
        new Dictionary<string, PolicylessTable>(StringComparer.Ordinal)
        {
            ["calculator_audit"] = new(
                "The engine input and result of a calculator run. A signed-in person reads "
                + "calculator_run and the typed result tables, so this table carries neither a grant nor a policy.",
                SeedCalculatorAuditAsync,
                (db, rowId, token) => db.CalculatorAudits.CountAsync(row => row.RunId == rowId, token)),
            ["auth_flow"] = new(
                "A mailed one-time code and the address it proves, held between the request and the confirmation. "
                + "A person who could read their own row could read the code, so the row proves nothing; it carries "
                + "neither a grant nor a policy.",
                SeedAuthFlowAsync,
                (db, rowId, token) => db.AuthFlows.CountAsync(row => row.Id == rowId, token)),
            ["consent_policy_version"] = new(
                "The consent policy registry is written by operations through service_role RPCs and read on a "
                + "caller's behalf by SECURITY DEFINER functions. No signed-in person reaches it directly, so it "
                + "carries neither a grant nor a policy.",
                SeedConsentPolicyVersionAsync,
                (db, rowId, token) => db.ConsentPolicyVersions.CountAsync(row => row.Id == rowId, token)),
            ["service_token"] = new(
                "Hashed service-to-service credentials, shared by no person and scoped to no person. There is no "
                + "per-person predicate a policy could carry, so it carries neither a grant nor a policy.",
                SeedServiceTokenAsync,
                (db, rowId, token) => db.ServiceTokens.CountAsync(row => row.Id == rowId, token)),
            ["meeting_booking"] = new(
                "A booking attempt, kept before the person may have an account and keyed by a hash of their email. "
                + "No session can name the person it belongs to, so it carries neither a grant nor a policy.",
                SeedMeetingBookingAsync,
                (db, rowId, token) => db.MeetingBookings.CountAsync(row => row.Id == rowId, token)),
            ["meeting_closed_day"] = new(
                "A date the meeting link offers no time on, the same for every person. There is no per-person "
                + "predicate a policy could carry, so it carries neither a grant nor a policy.",
                // service_role may only read this table, so the probe counts a row the schema script seeds.
                (_, _, _) => Task.FromResult(Guid.Empty),
                (db, _, token) => db.MeetingClosedDays.CountAsync(row => row.Day == SeededClosedDay, token)),
            ["finobo_consultant"] = new(
                "A customer consultant and their HubSpot owner id, the same whichever person books them. There is no "
                + "per-person predicate a policy could carry, so it carries neither a grant nor a policy.",
                SeedFinoboConsultantAsync,
                (db, rowId, token) => db.FinoboConsultants.CountAsync(row => row.Id == rowId, token)),
            ["bank"] = new(
                "The banks offered in onboarding, copied from HubSpot. It holds no personal data and belongs to no "
                + "person, and the backend serves it before any session exists, so it carries neither a grant nor a policy.",
                SeedBankAsync,
                (db, rowId, token) => db.Banks.CountAsync(row => row.Name == BankName(rowId), token)),
            ["property_enrichment_cache"] = new(
                "One enrichment per address, shared across customers and holding the loans registered on the "
                + "property. Only the backend reads or writes it, so it carries neither a grant nor a policy.",
                SeedEnrichmentCacheAsync,
                (db, rowId, token) => db.PropertyEnrichmentCaches.CountAsync(row => row.Id == rowId, token)),
        };

    private static async Task<Guid> SeedCalculatorAuditAsync(
        PlatformDbContext db,
        PlatformPerson person,
        CancellationToken cancellationToken)
    {
        var run = new CalculatorRun
        {
            PersonId = person.PersonId,
            CalculatorKey = "deny-note",
            CalculatorAudit = new CalculatorAudit
            {
                Input = "{}",
                Output = "{}",
            },
        };

        db.CalculatorRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        return run.Id;
    }

    private static async Task<Guid> SeedAuthFlowAsync(
        PlatformDbContext db,
        PlatformPerson person,
        CancellationToken cancellationToken)
    {
        var flow = new AuthFlow
        {
            PersonId = person.PersonId,
            Kind = "email_change",
            Subject = $"deny-note-{Guid.NewGuid():N}@finobo.test",
            SecretHash = HexOfTwoGuids(),
            ExpiresAt = DateTime.UtcNow.AddMinutes(15),
        };

        db.AuthFlows.Add(flow);
        await db.SaveChangesAsync(cancellationToken);

        return flow.Id;
    }

    private static async Task<Guid> SeedConsentPolicyVersionAsync(
        PlatformDbContext db,
        PlatformPerson person,
        CancellationToken cancellationToken)
    {
        var scheduled = new ConsentPolicyVersion
        {
            PolicyVersion = ScheduledPolicyVersion,
            EffectiveFrom = ScheduledEffectiveFrom,
            CreatedBy = "deny-note test",
        };

        db.ConsentPolicyVersions.Add(scheduled);
        await db.SaveChangesAsync(cancellationToken);

        return scheduled.Id;
    }

    private static async Task<Guid> SeedServiceTokenAsync(
        PlatformDbContext db,
        PlatformPerson person,
        CancellationToken cancellationToken)
    {
        var token = new ServiceToken
        {
            Name = $"deny-note-{Guid.NewGuid():N}",
            Purpose = "hubspot_sync",
            TokenHash = HexOfTwoGuids(),
        };

        db.ServiceTokens.Add(token);
        await db.SaveChangesAsync(cancellationToken);

        return token.Id;
    }

    private static async Task<Guid> SeedMeetingBookingAsync(
        PlatformDbContext db,
        PlatformPerson person,
        CancellationToken cancellationToken)
    {
        var attempt = new MeetingBooking
        {
            EmailKey = HexOfTwoGuids(),
            StartsAt = DateTime.UtcNow.AddDays(7),
            Status = "pending",
            LeaseExpiresAt = DateTime.UtcNow.AddMinutes(1),
            ExpiresAt = DateTime.UtcNow.AddDays(30),
        };

        db.MeetingBookings.Add(attempt);
        await db.SaveChangesAsync(cancellationToken);

        return attempt.Id;
    }

    /// <summary>A consultant row as the backend writes it, for the probes to look for.</summary>
    private static async Task<Guid> SeedFinoboConsultantAsync(
        PlatformDbContext db,
        PlatformPerson person,
        CancellationToken cancellationToken)
    {
        var consultant = new FinoboConsultant
        {
            Id = Guid.NewGuid(),
            Email = $"deny-note-{Guid.NewGuid():N}@finobo.test",
            HubspotOwnerId = "34017316",
        };

        db.FinoboConsultants.Add(consultant);
        await db.SaveChangesAsync(cancellationToken);

        return consultant.Id;
    }

    // Keyed by name, so the probe's id is carried in the name.
    private static async Task<Guid> SeedBankAsync(
        PlatformDbContext db,
        PlatformPerson person,
        CancellationToken cancellationToken)
    {
        var rowId = Guid.NewGuid();

        db.Banks.Add(new Bank { Name = BankName(rowId), HubspotValue = "deny-note", UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(cancellationToken);

        return rowId;
    }

    private static string BankName(Guid rowId) => $"deny-note-{rowId:N}";

    private static async Task<Guid> SeedEnrichmentCacheAsync(
        PlatformDbContext db,
        PlatformPerson person,
        CancellationToken cancellationToken)
    {
        var cached = new PropertyEnrichmentCache
        {
            Address = $"deny-note-{Guid.NewGuid():N}",
            PropertyData = "{}",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
        };

        db.PropertyEnrichmentCaches.Add(cached);
        await db.SaveChangesAsync(cancellationToken);

        return cached.Id;
    }

    /// <summary>
    /// 64 hex characters, the width of the SHA-256 hashes the seeded columns hold, and unique per
    /// call because <c>service_token.token_hash</c> is unique.
    /// </summary>
    private static string HexOfTwoGuids() => $"{Guid.NewGuid():N}{Guid.NewGuid():N}";

    /// <param name="DenyNote">Why this table is allowed to carry no policy.</param>
    /// <param name="Seed">Gives the table the row a deny probe has to fail to see.</param>
    /// <param name="Rows">Counts that row.</param>
    internal sealed record PolicylessTable(string DenyNote, SeedPolicylessRow Seed, CountPolicylessRow Rows);
}
