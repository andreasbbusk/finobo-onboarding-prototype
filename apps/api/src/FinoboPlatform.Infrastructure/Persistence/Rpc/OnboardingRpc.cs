using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Rpc;

/// <summary>
/// The four Postgres functions of the onboarding write path. Each commits its rows in one transaction,
/// so no failure leaves a partial write. See <c>docs/api/reference/postgres-functions.md</c>.
/// </summary>
public sealed class OnboardingRpc(PlatformDbContext context)
{
    /// <summary>
    /// <c>platform.start_onboarding_session</c> — creates the property, its person link and
    /// the optional valuation. <c>service_role</c> only, and a value needs its source.
    /// </summary>
    /// <returns>The property id.</returns>
    public Task<Guid> StartOnboardingSession(
        Guid personId,
        string propertyJson,
        decimal? estimatedValue,
        string? valueSource,
        CancellationToken cancellationToken) =>
        context.Database
            .SqlQueryRaw<Guid>(
                """
                select platform.start_onboarding_session(
                  p_person_id       => @person_id,
                  p_property        => @property,
                  p_estimated_value => @estimated_value,
                  p_value_source    => @value_source
                ) as "Value"
                """,
                RpcParameter.Uuid("person_id", personId),
                RpcParameter.Jsonb("property", propertyJson),
                RpcParameter.Numeric("estimated_value", estimatedValue),
                RpcParameter.Text("value_source", valueSource))
            .SingleAsync(cancellationToken);

    /// <summary>
    /// <c>platform.save_onboarding_goals</c> — replaces the goal set, so a re-submit never
    /// duplicates. <c>service_role</c> only.
    /// </summary>
    public async Task SaveOnboardingGoals(
        Guid personId,
        string goalsJson,
        CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlRawAsync(
            "select platform.save_onboarding_goals(p_person_id => @person_id, p_goals => @goals)",
            [
                RpcParameter.Uuid("person_id", personId),
                RpcParameter.Jsonb("goals", goalsJson),
            ],
            cancellationToken);

    /// <summary>
    /// <c>platform.save_onboarding_loans</c>: replaces the loan set with its links and mortgage detail. A
    /// superseded loan a calculator result references is soft-deleted so the audit survives. <c>service_role</c> only.
    /// </summary>
    public async Task SaveOnboardingLoans(
        Guid personId,
        string loansJson,
        Guid? propertyId,
        CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlRawAsync(
            """
            select platform.save_onboarding_loans(
              p_person_id   => @person_id,
              p_loans       => @loans,
              p_property_id => @property_id
            )
            """,
            [
                RpcParameter.Uuid("person_id", personId),
                RpcParameter.Jsonb("loans", loansJson),
                RpcParameter.Uuid("property_id", propertyId),
            ],
            cancellationToken);

    /// <summary>
    /// <c>platform.save_contact_with_consents</c>: contact PII with its consent events, refusing an empty
    /// consent array so PII never lands unconsented. <c>service_role</c> only; the <c>authenticated</c>
    /// path is <see cref="ConsentRpc.AppendConsentEvent"/>.
    /// </summary>
    public async Task SaveContactWithConsents(
        Guid personId,
        ContactConsentWrite contact,
        CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlRawAsync(
            """
            select platform.save_contact_with_consents(
              p_person_id  => @person_id,
              p_first_name => @first_name,
              p_last_name  => @last_name,
              p_email      => @email,
              p_consents   => @consents,
              p_phone      => @phone,
              p_source     => @source
            )
            """,
            [
                RpcParameter.Uuid("person_id", personId),
                RpcParameter.Text("first_name", contact.FirstName),
                RpcParameter.Text("last_name", contact.LastName),
                RpcParameter.Text("email", contact.Email),
                RpcParameter.Jsonb("consents", contact.ConsentsJson),
                RpcParameter.Text("phone", contact.Phone),
                RpcParameter.Text("source", contact.Source),
            ],
            cancellationToken);
}
