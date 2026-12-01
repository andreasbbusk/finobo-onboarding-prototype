using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// A household is nothing but its id — who belongs to it is recorded on platform.person.household_id. No updated_at: nothing writes this row after insert.
/// </summary>
public partial class Household
{
    public Guid Id { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Fixed expenses of the household in kroner a month. Null where none was given.
    /// </summary>
    public decimal? FixedMonthlyExpenses { get; set; }

    public virtual ICollection<HouseholdInvite> HouseholdInvites { get; set; } = new List<HouseholdInvite>();

    public virtual ICollection<Person> People { get; set; } = new List<Person>();
}
