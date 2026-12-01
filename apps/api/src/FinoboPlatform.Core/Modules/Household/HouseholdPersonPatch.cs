using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Primitives;

namespace FinoboPlatform.Core.Modules.Household;

/// <summary>A partial update of a household member.</summary>
public sealed record HouseholdPersonPatch
{
    /// <summary>Given name; null clears it.</summary>
    public PatchValue<string?> FirstName { get; init; }

    /// <summary>Family name; null clears it.</summary>
    public PatchValue<string?> LastName { get; init; }

    /// <summary>Date of birth; null clears it.</summary>
    public PatchValue<DateOnly?> DateOfBirth { get; init; }

    /// <summary>Job title; null clears it. Refused on a child.</summary>
    public PatchValue<string?> JobTitle { get; init; }

    /// <summary>Start date of the current job; null clears it. Refused on a child.</summary>
    public PatchValue<DateOnly?> HiredOn { get; init; }

    /// <summary>Email; null clears it. Refused when the target already has a login.</summary>
    public PatchValue<string?> Email { get; init; }

    /// <summary>Phone; null clears it. Refused when the target already has a login.</summary>
    public PatchValue<string?> Phone { get; init; }

    /// <summary>Whether the child lives with the caller part time. Refused on an adult.</summary>
    public PatchValue<bool> IsPartTime { get; init; }

    /// <summary>The new current income, or null where <c>economy</c> was omitted. Refused on a child.</summary>
    public EconomyPatch? Economy { get; init; }

    public void GuardAgainst(bool isChild, bool hasLogin)
    {
        if (Economy is not null && isChild)
        {
            throw new BadRequestException(HouseholdMessages.EconomyNotValidForChild);
        }

        if ((JobTitle.Provided || HiredOn.Provided) && isChild)
        {
            throw new BadRequestException(HouseholdMessages.EmploymentNotValidForChild);
        }

        if (IsPartTime.Provided && !isChild)
        {
            throw new BadRequestException(HouseholdMessages.IsPartTimeNotValidForAdult);
        }

        if ((Email.Provided || Phone.Provided) && hasLogin)
        {
            throw new BadRequestException(HouseholdMessages.ContactLockedByLogin);
        }
    }
}
