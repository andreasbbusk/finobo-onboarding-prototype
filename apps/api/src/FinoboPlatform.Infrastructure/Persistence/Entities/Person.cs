using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class Person
{
    public Guid Id { get; set; }

    public Guid? AuthUserId { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public string? Address { get; set; }

    public int? ZipCode { get; set; }

    public string? City { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// The household this row belongs to, or null for an account not yet linked to one.
    /// </summary>
    public Guid? HouseholdId { get; set; }

    /// <summary>
    /// Which array this row lands in on the wire: children[] when true, adults[] when false.
    /// </summary>
    public bool IsChild { get; set; }

    /// <summary>
    /// Child-only attribute (person_is_part_time_child_only_chk). Defaults false; an adult row may never carry true.
    /// </summary>
    public bool IsPartTime { get; set; }

    public DateOnly? DateOfBirth { get; set; }

    /// <summary>
    /// Identity/employment field. Income lives on platform.economy, adults only.
    /// </summary>
    public string? JobTitle { get; set; }

    public DateOnly? HiredOn { get; set; }

    public DateTime? PhoneConfirmedAt { get; set; }

    public DateTime? OnboardingCompletedAt { get; set; }

    /// <summary>
    /// Access tokens issued before this instant are refused. Written by the backend only.
    /// </summary>
    public DateTime? SessionsValidFrom { get; set; }

    /// <summary>
    /// Until when the pre-account case on this row may be claimed: the expiry of the phone proof it was stored under. Null on every other row.
    /// </summary>
    public DateTime? ClaimExpiresAt { get; set; }

    /// <summary>
    /// Current bank of the person, as its HubSpot option value. Null where none was given.
    /// </summary>
    public string? CurrentBank { get; set; }

    public virtual ICollection<AuthFlow> AuthFlows { get; set; } = new List<AuthFlow>();

    public virtual ICollection<CalculatorRun> CalculatorRuns { get; set; } = new List<CalculatorRun>();

    public virtual ICollection<ConsentEvent> ConsentEvents { get; set; } = new List<ConsentEvent>();

    public virtual ICollection<Economy> Economies { get; set; } = new List<Economy>();

    public virtual ICollection<Goal> Goals { get; set; } = new List<Goal>();

    public virtual Household? Household { get; set; }

    public virtual ICollection<HouseholdInvite> HouseholdInviteInvitedByPeople { get; set; } = new List<HouseholdInvite>();

    public virtual ICollection<HouseholdInvite> HouseholdInviteInvitedPeople { get; set; } = new List<HouseholdInvite>();

    public virtual ICollection<Loan> Loans { get; set; } = new List<Loan>();

    public virtual ICollection<Property> Properties { get; set; } = new List<Property>();
}
