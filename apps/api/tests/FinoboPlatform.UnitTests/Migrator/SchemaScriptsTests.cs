using FinoboPlatform.Migrator;
using Xunit;

namespace FinoboPlatform.UnitTests.Migrator;

public sealed class SchemaScriptsTests
{
    /// <summary>
    /// Every schema script, the bootstrap scripts, the hardening, the seed and the invariant. A hard
    /// number, so a script that stops being embedded fails here rather than silently not running.
    /// </summary>
    private const int ScriptCount = 67;

    private static readonly string[] SchemaScriptNames =
    [
        "20260616000000_initial_schema.sql",
        "20260630000000_editable_consent_policy_version.sql",
        "20260630120000_onboarding_calculator.sql",
        "20260702120000_merge_onboarding_person.sql",
        "20260703120000_drop_loan_interest_only_end_date.sql",
        "20260703130000_otp_hardening.sql",
        "20260706132400_create_calculator_run.sql",
        "20260707074714_onboarding_atomic_writes.sql",
        "20260708120000_otp_phone_binding.sql",
        "20260710120000_service_token.sql",
        "20260729120000_repoint_save_contact_consents_policy_version.sql",
        "20260731130000_onboarding_registration.sql",
        "20260805130000_remove_anon_onboarding.sql",
        "20260805140000_otp_auth_phone_confirm.sql",
        "20260810140000_rename_enrichment_domain.sql",
        "20260811120000_validate_property_value_source_check.sql",
        "20260828120000_onboarding_loan_repayment.sql",
        "20260828130000_property_enrichment_cache_one_row_per_address.sql",
        "20260901120000_household.sql",
        "20260901120100_household_person_index.sql",
        "20260902120000_create_household.sql",
        "20260908120000_person_owned_identity_state.sql",
        "20260909120000_household_economy.sql",
        "20260909120000_revocation_floor_and_auth_flow.sql",
        "20260910120000_signup_and_reset_auth_flows.sql",
        "20260910180000_password_reset_credential.sql",
        "20260911120000_onboarding_signup_auth_flow.sql",
        "20260911140000_auth_flow_one_constraint.sql",
        "20260916120000_household_invite.sql",
        "20260921120000_person_email_unique_index.sql",
        "20260929120000_split_calculator_run.sql",
        "20260930120000_drop_dead_objects_and_anon.sql",
        "20261005120000_property_value_real_sources.sql",
        "20261005130000_refinancing_calculator_results.sql",
        "20261008120000_invite_sign_up_flow.sql",
        "20261008120100_validate_invite_sign_up_flow.sql",
        "20261014120000_household_invite_mailed_at.sql",
        "20261019120000_email_change_current_address.sql",
        "20261020120000_phone_change_auth_flow.sql",
        "20261020120000_property_enrichment_cache_facts.sql",
        "20261023120000_drop_low_risk_payment.sql",
        "20261023130000_rename_new_monthly_payment.sql",
        "20261023140000_loan_to_value.sql",
        "20261026120000_meeting_booking.sql",
        "20261027120000_meeting_booking_guard.sql",
        "20261028120000_onboarding_goal_kinds.sql",
        "20261029120000_person_claim_expires_at.sql",
        "20261030120000_property_enrichment_cache_backend_only.sql",
        "20261102120000_drop_meeting_booking_hubspot_columns.sql",
        "20261102120000_loan_monthly_payment.sql",
        "20261103120000_meeting_booking_consultant.sql",
        "20261103130000_bank.sql",
        "20261103130000_meeting_booking_calendar_event.sql",
        "20261103140000_current_bank_and_fixed_expenses.sql",
        "20261105120000_meeting_closed_day.sql",
        "20261105130000_finobo_consultant.sql",
        "20261106120000_finobo_consultant_sync.sql",
        "20261106130000_finobo_consultant_photo.sql",
        "20261112120000_meeting_booking_cancelled.sql",
        "20261202120000_drop_unused_identity_tables.sql",
    ];

    [Fact]
    public void Every_script_the_runner_applies_is_embedded_in_it()
    {
        Assert.Equal(ScriptCount, SchemaScripts.AllInOrder().Count);
    }

    [Fact]
    public void The_bootstrap_runs_before_the_schema_and_the_invariant_runs_last()
    {
        var phases = SchemaScripts.AllInOrder().Select(SchemaScripts.Phase).ToList();

        Assert.Equal(phases.Order(), phases);
        Assert.Equal(0, phases[0]);
        Assert.True(SchemaScripts.Invariant(SchemaScripts.AllInOrder()[^1]));
    }

    [Fact]
    public void The_schema_scripts_are_the_applied_ones_in_filename_order()
    {
        var applied = SchemaScripts.AllInOrder()
            .Where(SchemaScripts.Schema)
            .Select(name => name[(name.LastIndexOf("Schema.", StringComparison.Ordinal) + 7)..]);

        Assert.Equal(SchemaScriptNames, applied);
    }

    [Fact]
    public void The_hardening_runs_after_every_schema_script()
    {
        var order = SchemaScripts.AllInOrder();
        var lastSchema = order.ToList().FindLastIndex(name => SchemaScripts.Schema(name));

        Assert.True(IndexOf(order, SchemaScripts.Hardening) > lastSchema);
    }

    [Fact]
    public void The_seed_runs_after_the_hardening_that_lets_it_write()
    {
        var order = SchemaScripts.AllInOrder();

        Assert.True(IndexOf(order, SchemaScripts.Seed) > IndexOf(order, SchemaScripts.Hardening));
    }

    [Fact]
    public void Each_script_belongs_to_exactly_one_phase()
    {
        var filters = new[]
        {
            SchemaScripts.Bootstrap, SchemaScripts.Schema, SchemaScripts.Hardening,
            SchemaScripts.Seed, SchemaScripts.Invariant,
        };

        Assert.All(
            SchemaScripts.AllInOrder(),
            name => Assert.Equal(1, filters.Count(matches => matches(name))));
    }

    private static int IndexOf(IReadOnlyList<string> order, Func<string, bool> phase)
    {
        for (var index = 0; index < order.Count; index++)
        {
            if (phase(order[index]))
            {
                return index;
            }
        }

        return -1;
    }
}
