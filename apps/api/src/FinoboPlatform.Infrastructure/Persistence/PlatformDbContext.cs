using System;
using System.Collections.Generic;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence;

public partial class PlatformDbContext : DbContext
{
    public PlatformDbContext(DbContextOptions<PlatformDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<AuthFlow> AuthFlows { get; set; }

    public virtual DbSet<Bank> Banks { get; set; }

    public virtual DbSet<CalculatorAudit> CalculatorAudits { get; set; }

    public virtual DbSet<CalculatorResultRefinancing> CalculatorResultRefinancings { get; set; }

    public virtual DbSet<CalculatorRun> CalculatorRuns { get; set; }

    public virtual DbSet<Consent> Consents { get; set; }

    public virtual DbSet<ConsentEvent> ConsentEvents { get; set; }

    public virtual DbSet<ConsentPolicyVersion> ConsentPolicyVersions { get; set; }

    public virtual DbSet<Economy> Economies { get; set; }

    public virtual DbSet<FinoboConsultant> FinoboConsultants { get; set; }

    public virtual DbSet<Goal> Goals { get; set; }

    public virtual DbSet<Household> Households { get; set; }

    public virtual DbSet<HouseholdInvite> HouseholdInvites { get; set; }

    public virtual DbSet<Loan> Loans { get; set; }

    public virtual DbSet<MeetingBooking> MeetingBookings { get; set; }

    public virtual DbSet<MeetingClosedDay> MeetingClosedDays { get; set; }

    public virtual DbSet<MortgageLoan> MortgageLoans { get; set; }

    public virtual DbSet<Person> People { get; set; }

    public virtual DbSet<Property> Properties { get; set; }

    public virtual DbSet<PropertyEnrichmentCache> PropertyEnrichmentCaches { get; set; }

    public virtual DbSet<PropertyValue> PropertyValues { get; set; }

    public virtual DbSet<ServiceToken> ServiceTokens { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuthFlow>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("auth_flow_pkey");

            entity.ToTable("auth_flow", "platform", tb => tb.HasComment("One-time codes standing between a request and its confirmation: Finobo's own, or the identity tenant's held by continuation token. Backend-only: no customer grant."));

            entity.HasIndex(e => new { e.PersonId, e.Kind }, "auth_flow_person_idx");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.Attempts).HasColumnName("attempts");
            entity.Property(e => e.ContinuationToken)
                .HasComment("The identity tenant's handle on an unfinished flow. Null where the code is Finobo's own.")
                .HasColumnName("continuation_token");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.Kind).HasColumnName("kind");
            entity.Property(e => e.PersonId).HasColumnName("person_id");
            entity.Property(e => e.SecretHash).HasColumnName("secret_hash");
            entity.Property(e => e.Subject).HasColumnName("subject");

            entity.HasOne(d => d.Person).WithMany(p => p.AuthFlows)
                .HasForeignKey(d => d.PersonId)
                .HasConstraintName("auth_flow_person_id_fkey");
        });

        modelBuilder.Entity<Bank>(entity =>
        {
            entity.HasKey(e => e.Name).HasName("bank_pkey");

            entity.ToTable("bank", "platform", tb => tb.HasComment("The banks offered in onboarding, copied from a HubSpot property's visible options. Backend-only: no customer grant."));

            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.HubspotValue).HasColumnName("hubspot_value");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
        });

        modelBuilder.Entity<CalculatorAudit>(entity =>
        {
            entity.HasKey(e => e.RunId).HasName("calculator_audit_pkey");

            entity.ToTable("calculator_audit", "platform", tb => tb.HasComment("The engine input and result of one calculator run, enough to recompute it. No customer grant and no customer policy."));

            entity.Property(e => e.RunId)
                .ValueGeneratedNever()
                .HasColumnName("run_id");
            entity.Property(e => e.Input)
                .HasColumnType("jsonb")
                .HasColumnName("input");
            entity.Property(e => e.Output)
                .HasColumnType("jsonb")
                .HasColumnName("output");

            entity.HasOne(d => d.Run).WithOne(p => p.CalculatorAudit)
                .HasForeignKey<CalculatorAudit>(d => d.RunId)
                .HasConstraintName("calculator_audit_run_id_fkey");
        });

        modelBuilder.Entity<CalculatorResultRefinancing>(entity =>
        {
            entity.HasKey(e => e.RunId).HasName("calculator_result_refinancing_pkey");

            entity.ToTable("calculator_result_refinancing", "platform", tb => tb.HasComment("The figures one refinancing run showed, in whole kroner, and the rules version that produced them. The signed-in person may read their own rows."));

            entity.Property(e => e.RunId)
                .ValueGeneratedNever()
                .HasColumnName("run_id");
            entity.Property(e => e.CurrentMonthlyPayment)
                .HasPrecision(14, 2)
                .HasColumnName("current_monthly_payment");
            entity.Property(e => e.DebtReduction)
                .HasPrecision(14, 2)
                .HasColumnName("debt_reduction");
            entity.Property(e => e.FreeEquity)
                .HasPrecision(14, 2)
                .HasColumnName("free_equity");
            entity.Property(e => e.LoanToValue)
                .HasComment("The loan-to-value the run showed: a fraction rounded to 4 decimals, not kroner, in an unbounded numeric since it is never capped.")
                .HasColumnName("loan_to_value");
            entity.Property(e => e.MonthlySavings)
                .HasPrecision(14, 2)
                .HasColumnName("monthly_savings");
            entity.Property(e => e.NewMonthlyPayment)
                .HasPrecision(14, 2)
                .HasColumnName("new_monthly_payment");
            entity.Property(e => e.RulesVersion).HasColumnName("rules_version");
            entity.Property(e => e.YearlySavings)
                .HasPrecision(14, 2)
                .HasColumnName("yearly_savings");

            entity.HasOne(d => d.Run).WithOne(p => p.CalculatorResultRefinancing)
                .HasForeignKey<CalculatorResultRefinancing>(d => d.RunId)
                .HasConstraintName("calculator_result_refinancing_run_id_fkey");
        });

        modelBuilder.Entity<CalculatorRun>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("calculator_run_pkey");

            entity.ToTable("calculator_run", "platform", tb => tb.HasComment("One calculator execution for a person. The signed-in person may read their own rows. The stored input and output live on calculator_audit."));

            entity.HasIndex(e => new { e.PersonId, e.CalculatorKey, e.CreatedAt }, "calculator_run_person_idx").IsDescending(false, false, true);

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.CalculatorKey).HasColumnName("calculator_key");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.PersonId).HasColumnName("person_id");

            entity.HasOne(d => d.Person).WithMany(p => p.CalculatorRuns)
                .HasForeignKey(d => d.PersonId)
                .HasConstraintName("calculator_run_person_id_fkey");
        });

        modelBuilder.Entity<Consent>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("consent", "platform")
                .HasAnnotation("Npgsql:StorageParameter:security_invoker", "true");

            entity.Property(e => e.ConsentType).HasColumnName("consent_type");
            entity.Property(e => e.DecidedAt).HasColumnName("decided_at");
            entity.Property(e => e.Granted).HasColumnName("granted");
            entity.Property(e => e.PersonId).HasColumnName("person_id");
            entity.Property(e => e.PolicyVersion).HasColumnName("policy_version");
            entity.Property(e => e.Source).HasColumnName("source");
        });

        modelBuilder.Entity<ConsentEvent>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("consent_event_pkey");

            entity.ToTable("consent_event", "platform");

            entity.HasIndex(e => new { e.PersonId, e.ConsentType, e.CreatedAt }, "consent_event_person_idx").IsDescending(false, false, true);

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.ConsentText).HasColumnName("consent_text");
            entity.Property(e => e.ConsentType).HasColumnName("consent_type");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.Granted).HasColumnName("granted");
            entity.Property(e => e.PersonId).HasColumnName("person_id");
            entity.Property(e => e.PolicyVersion).HasColumnName("policy_version");
            entity.Property(e => e.Source).HasColumnName("source");

            entity.HasOne(d => d.Person).WithMany(p => p.ConsentEvents)
                .HasForeignKey(d => d.PersonId)
                .HasConstraintName("consent_event_person_id_fkey");
        });

        modelBuilder.Entity<ConsentPolicyVersion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("consent_policy_version_pkey");

            entity.ToTable("consent_policy_version", "platform");

            entity.HasIndex(e => e.EffectiveFrom, "consent_policy_version_effective_from_active_uidx")
                .IsUnique()
                .HasFilter("(cancelled_at IS NULL)");

            entity.HasIndex(e => e.PolicyVersion, "consent_policy_version_policy_version_key").IsUnique();

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.CancelledAt).HasColumnName("cancelled_at");
            entity.Property(e => e.CancelledBy).HasColumnName("cancelled_by");
            entity.Property(e => e.ChangeReason).HasColumnName("change_reason");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.CreatedBy).HasColumnName("created_by");
            entity.Property(e => e.EffectiveFrom).HasColumnName("effective_from");
            entity.Property(e => e.PolicyVersion).HasColumnName("policy_version");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.UpdatedBy).HasColumnName("updated_by");
        });

        modelBuilder.Entity<Economy>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("economy_pkey");

            entity.ToTable("economy", "platform", tb => tb.HasComment("Income history per adult. One row is one recorded gross/net pair; current is the latest by (created_at, id). Amounts on the latest row may be corrected in place; older rows stay. No previous_* columns — history is the other rows for that person_id."));

            entity.HasIndex(e => new { e.PersonId, e.CreatedAt, e.Id }, "economy_person_created_at");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("clock_timestamp()")
                .HasComment("When this pair was written. Storage/order only, not a GET field: orders the history arrays and decides which row is current. clock_timestamp() so two inserts in one transaction never share a stamp.")
                .HasColumnName("created_at");
            entity.Property(e => e.GrossIncomeMonthly)
                .HasPrecision(12, 2)
                .HasColumnName("gross_income_monthly");
            entity.Property(e => e.NetIncomeMonthly)
                .HasPrecision(12, 2)
                .HasColumnName("net_income_monthly");
            entity.Property(e => e.PersonId).HasColumnName("person_id");

            entity.HasOne(d => d.Person).WithMany(p => p.Economies)
                .HasForeignKey(d => d.PersonId)
                .HasConstraintName("economy_person_id_fkey");
        });

        modelBuilder.Entity<FinoboConsultant>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("finobo_consultant_pkey");

            entity.ToTable("finobo_consultant", "platform", tb => tb.HasComment("A member of the customer consultant group: mail, names and photo from Graph, HubSpot owner id, and the dates they can be booked between. Backend-only: no customer grant."));

            entity.Property(e => e.Id)
                .ValueGeneratedNever()
                .HasColumnName("id");
            entity.Property(e => e.ActiveFrom).HasColumnName("active_from");
            entity.Property(e => e.Email).HasColumnName("email");
            entity.Property(e => e.FirstName).HasColumnName("first_name");
            entity.Property(e => e.HubspotOwnerId).HasColumnName("hubspot_owner_id");
            entity.Property(e => e.InactiveFrom).HasColumnName("inactive_from");
            entity.Property(e => e.LastName).HasColumnName("last_name");
            entity.Property(e => e.Photo).HasColumnName("photo");
        });

        modelBuilder.Entity<Goal>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("goal_pkey");

            entity.ToTable("goal", "platform");

            entity.HasIndex(e => e.PersonId, "goal_person_idx").HasFilter("(deleted_at IS NULL)");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
            entity.Property(e => e.FreeText).HasColumnName("free_text");
            entity.Property(e => e.Kind).HasColumnName("kind");
            entity.Property(e => e.PersonId).HasColumnName("person_id");

            entity.HasOne(d => d.Person).WithMany(p => p.Goals)
                .HasForeignKey(d => d.PersonId)
                .HasConstraintName("goal_person_id_fkey");
        });

        modelBuilder.Entity<Household>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("household_pkey");

            entity.ToTable("household", "platform", tb => tb.HasComment("A household is nothing but its id — who belongs to it is recorded on platform.person.household_id. No updated_at: nothing writes this row after insert."));

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.FixedMonthlyExpenses)
                .HasPrecision(12, 2)
                .HasComment("Fixed expenses of the household in kroner a month. Null where none was given.")
                .HasColumnName("fixed_monthly_expenses");
        });

        modelBuilder.Entity<HouseholdInvite>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("household_invite_pkey");

            entity.ToTable("household_invite", "platform", tb => tb.HasComment("One row per invite. The address lives on platform.person via invited_person_id. expires_at is set by the API (now() + HouseholdFieldRules.InviteTtl), with no SQL default. Membership stays on platform.person.household_id."));

            entity.HasIndex(e => e.TokenHash, "household_invite_token_hash_key").IsUnique();

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.AcceptedAt).HasColumnName("accepted_at");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.ExpiresAt)
                .HasComment("Set by the API to now() + HouseholdFieldRules.InviteTtl. No SQL default.")
                .HasColumnName("expires_at");
            entity.Property(e => e.HouseholdId).HasColumnName("household_id");
            entity.Property(e => e.InvitedByPersonId)
                .HasComment("The adult who sent the invite. No ON DELETE CASCADE: they leave the household before they can be removed.")
                .HasColumnName("invited_by_person_id");
            entity.Property(e => e.InvitedPersonId)
                .HasComment("The person being invited. Deleting that person deletes their live invite.")
                .HasColumnName("invited_person_id");
            entity.Property(e => e.MailedAt)
                .HasComment("When the invite mail was delivered. Null until then, and a row with no mailed_at is never live.")
                .HasColumnName("mailed_at");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            entity.Property(e => e.TokenHash)
                .HasComment("SHA-256 hex of the mailed token (ServiceTokenSecret.Hash). Plaintext is never stored, and authenticated has no grant on this column.")
                .HasColumnName("token_hash");

            entity.HasOne(d => d.Household).WithMany(p => p.HouseholdInvites)
                .HasForeignKey(d => d.HouseholdId)
                .HasConstraintName("household_invite_household_id_fkey");

            entity.HasOne(d => d.InvitedByPerson).WithMany(p => p.HouseholdInviteInvitedByPeople)
                .HasForeignKey(d => d.InvitedByPersonId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("household_invite_invited_by_person_id_fkey");

            entity.HasOne(d => d.InvitedPerson).WithMany(p => p.HouseholdInviteInvitedPeople)
                .HasForeignKey(d => d.InvitedPersonId)
                .HasConstraintName("household_invite_invited_person_id_fkey");
        });

        modelBuilder.Entity<Loan>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("loan_pkey");

            entity.ToTable("loan", "platform");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.Category).HasColumnName("category");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
            entity.Property(e => e.DeletedReason).HasColumnName("deleted_reason");
            entity.Property(e => e.InterestRate)
                .HasPrecision(10, 4)
                .HasColumnName("interest_rate");
            entity.Property(e => e.MonthlyPayment)
                .HasPrecision(14, 2)
                .HasComment("What the loan costs each month today, in whole kroner, from the onboarding calculation that wrote the row. Null on a row written without one.")
                .HasColumnName("monthly_payment");
            entity.Property(e => e.Note).HasColumnName("note");
            entity.Property(e => e.PropertyId).HasColumnName("property_id");
            entity.Property(e => e.RateType).HasColumnName("rate_type");
            entity.Property(e => e.RemainingDebt)
                .HasPrecision(12, 2)
                .HasColumnName("remaining_debt");
            entity.Property(e => e.RemainingTermYears).HasColumnName("remaining_term_years");
            entity.Property(e => e.Repayment)
                .HasComment("Whether the loan is on an amortising (afdrag) or interest-only (afdragsfri) profile.")
                .HasColumnName("repayment");
            entity.Property(e => e.UpdatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.Property).WithMany(p => p.Loans)
                .HasForeignKey(d => d.PropertyId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("loan_property_id_fkey");

            entity.HasMany(d => d.People).WithMany(p => p.Loans)
                .UsingEntity<Dictionary<string, object>>(
                    "LoanPerson",
                    r => r.HasOne<Person>().WithMany()
                        .HasForeignKey("PersonId")
                        .HasConstraintName("loan_person_person_id_fkey"),
                    l => l.HasOne<Loan>().WithMany()
                        .HasForeignKey("LoanId")
                        .HasConstraintName("loan_person_loan_id_fkey"),
                    j =>
                    {
                        j.HasKey("LoanId", "PersonId").HasName("loan_person_pkey");
                        j.ToTable("loan_person", "platform");
                        j.IndexerProperty<Guid>("LoanId").HasColumnName("loan_id");
                        j.IndexerProperty<Guid>("PersonId").HasColumnName("person_id");
                    });
        });

        modelBuilder.Entity<MeetingBooking>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("meeting_booking_pkey");

            entity.ToTable("meeting_booking", "platform", tb => tb.HasComment("One row per meeting booking attempt, keyed by a hash of the email. Backend-only: no customer grant."));

            entity.HasIndex(e => e.EmailKey, "meeting_booking_email_key_idx");

            entity.HasIndex(e => e.ExpiresAt, "meeting_booking_expires_at_idx");

            entity.HasIndex(e => e.EmailKey, "meeting_booking_one_pending_per_person_idx")
                .IsUnique()
                .HasFilter("(status = 'pending'::text)");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.CalendarEventId).HasColumnName("calendar_event_id");
            entity.Property(e => e.ConsultantId).HasColumnName("consultant_id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.EmailKey).HasColumnName("email_key");
            entity.Property(e => e.EndsAt).HasColumnName("ends_at");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.HttpStatus).HasColumnName("http_status");
            entity.Property(e => e.LeaseExpiresAt).HasColumnName("lease_expires_at");
            entity.Property(e => e.ResolvedAt).HasColumnName("resolved_at");
            entity.Property(e => e.StartsAt).HasColumnName("starts_at");
            entity.Property(e => e.Status).HasColumnName("status");
        });

        modelBuilder.Entity<MeetingClosedDay>(entity =>
        {
            entity.HasKey(e => e.Day).HasName("meeting_closed_day_pkey");

            entity.ToTable("meeting_closed_day", "platform", tb => tb.HasComment("A Copenhagen date the meeting link offers no time on. Backend-only: no customer grant, and the API only reads it."));

            entity.Property(e => e.Day).HasColumnName("day");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.Name).HasColumnName("name");
        });

        modelBuilder.Entity<MortgageLoan>(entity =>
        {
            entity.HasKey(e => e.LoanId).HasName("mortgage_loan_pkey");

            entity.ToTable("mortgage_loan", "platform");

            entity.Property(e => e.LoanId)
                .ValueGeneratedNever()
                .HasColumnName("loan_id");
            entity.Property(e => e.OtherVariableRateType).HasColumnName("other_variable_rate_type");
            entity.Property(e => e.RefinancingDate).HasColumnName("refinancing_date");
            entity.Property(e => e.VariableSubtype).HasColumnName("variable_subtype");

            entity.HasOne(d => d.Loan).WithOne(p => p.MortgageLoan)
                .HasForeignKey<MortgageLoan>(d => d.LoanId)
                .HasConstraintName("mortgage_loan_loan_id_fkey");
        });

        modelBuilder.Entity<Person>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("person_pkey");

            entity.ToTable("person", "platform");

            entity.HasIndex(e => e.AuthUserId, "person_auth_user_id_key").IsUnique();

            entity.HasIndex(e => new { e.HouseholdId, e.IsChild, e.CreatedAt, e.Id }, "person_household_idx");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.Address).HasColumnName("address");
            entity.Property(e => e.AuthUserId).HasColumnName("auth_user_id");
            entity.Property(e => e.City).HasColumnName("city");
            entity.Property(e => e.ClaimExpiresAt)
                .HasComment("Until when the pre-account case on this row may be claimed: the expiry of the phone proof it was stored under. Null on every other row.")
                .HasColumnName("claim_expires_at");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.CurrentBank)
                .HasComment("Current bank of the person, as its HubSpot option value. Null where none was given.")
                .HasColumnName("current_bank");
            entity.Property(e => e.DateOfBirth).HasColumnName("date_of_birth");
            entity.Property(e => e.Email).HasColumnName("email");
            entity.Property(e => e.FirstName).HasColumnName("first_name");
            entity.Property(e => e.HiredOn).HasColumnName("hired_on");
            entity.Property(e => e.HouseholdId)
                .HasComment("The household this row belongs to, or null for an account not yet linked to one.")
                .HasColumnName("household_id");
            entity.Property(e => e.IsChild)
                .HasComment("Which array this row lands in on the wire: children[] when true, adults[] when false.")
                .HasColumnName("is_child");
            entity.Property(e => e.IsPartTime)
                .HasComment("Child-only attribute (person_is_part_time_child_only_chk). Defaults false; an adult row may never carry true.")
                .HasColumnName("is_part_time");
            entity.Property(e => e.JobTitle)
                .HasComment("Identity/employment field. Income lives on platform.economy, adults only.")
                .HasColumnName("job_title");
            entity.Property(e => e.LastName).HasColumnName("last_name");
            entity.Property(e => e.OnboardingCompletedAt).HasColumnName("onboarding_completed_at");
            entity.Property(e => e.Phone).HasColumnName("phone");
            entity.Property(e => e.PhoneConfirmedAt).HasColumnName("phone_confirmed_at");
            entity.Property(e => e.SessionsValidFrom)
                .HasComment("Access tokens issued before this instant are refused. Written by the backend only.")
                .HasColumnName("sessions_valid_from");
            entity.Property(e => e.UpdatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("updated_at");
            entity.Property(e => e.ZipCode).HasColumnName("zip_code");

            entity.HasOne(d => d.Household).WithMany(p => p.People)
                .HasForeignKey(d => d.HouseholdId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("person_household_id_fkey");
        });

        modelBuilder.Entity<Property>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("property_pkey");

            entity.ToTable("property", "platform");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.Address).HasColumnName("address");
            entity.Property(e => e.City).HasColumnName("city");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
            entity.Property(e => e.DeletedReason).HasColumnName("deleted_reason");
            entity.Property(e => e.PropertyType).HasColumnName("property_type");
            entity.Property(e => e.SquareMeters).HasColumnName("square_meters");
            entity.Property(e => e.UpdatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("updated_at");
            entity.Property(e => e.ZipCode).HasColumnName("zip_code");

            entity.HasMany(d => d.People).WithMany(p => p.Properties)
                .UsingEntity<Dictionary<string, object>>(
                    "PropertyPerson",
                    r => r.HasOne<Person>().WithMany()
                        .HasForeignKey("PersonId")
                        .HasConstraintName("property_person_person_id_fkey"),
                    l => l.HasOne<Property>().WithMany()
                        .HasForeignKey("PropertyId")
                        .HasConstraintName("property_person_property_id_fkey"),
                    j =>
                    {
                        j.HasKey("PropertyId", "PersonId").HasName("property_person_pkey");
                        j.ToTable("property_person", "platform");
                        j.IndexerProperty<Guid>("PropertyId").HasColumnName("property_id");
                        j.IndexerProperty<Guid>("PersonId").HasColumnName("person_id");
                    });
        });

        modelBuilder.Entity<PropertyEnrichmentCache>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("resights_cache_pkey");

            entity.ToTable("property_enrichment_cache", "platform", tb => tb.HasComment("One enrichment per address slug, shared across customers and holding the registered loans. Backend-only: no customer grant."));

            entity.HasIndex(e => e.Address, "property_enrichment_cache_address_key").IsUnique();

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.Address).HasColumnName("address");
            entity.Property(e => e.BbrNumber).HasColumnName("bbr_number");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.PropertyData)
                .HasColumnType("jsonb")
                .HasColumnName("property_data");
        });

        modelBuilder.Entity<PropertyValue>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("property_value_pkey");

            entity.ToTable("property_value", "platform");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.PropertyId).HasColumnName("property_id");
            entity.Property(e => e.Source).HasColumnName("source");
            entity.Property(e => e.Value)
                .HasPrecision(12, 2)
                .HasColumnName("value");

            entity.HasOne(d => d.Property).WithMany(p => p.PropertyValues)
                .HasForeignKey(d => d.PropertyId)
                .HasConstraintName("property_value_property_id_fkey");
        });

        modelBuilder.Entity<ServiceToken>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("service_token_pkey");

            entity.ToTable("service_token", "platform");

            entity.HasIndex(e => new { e.Purpose, e.TokenHash }, "service_token_lookup_idx").HasFilter("(revoked_at IS NULL)");

            entity.HasIndex(e => e.TokenHash, "service_token_token_hash_key").IsUnique();

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("now()")
                .HasColumnName("created_at");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
            entity.Property(e => e.LastUsedAt).HasColumnName("last_used_at");
            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.Purpose).HasColumnName("purpose");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at");
            entity.Property(e => e.TokenHash).HasColumnName("token_hash");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
