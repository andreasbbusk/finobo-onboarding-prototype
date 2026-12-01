namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>
/// The wire spelling of each <see cref="GoalKind"/>, which is also the <c>goal_kind_chk</c> value,
/// and the way back.
/// </summary>
public static class GoalKinds
{
    /// <summary>Wire and database value for <see cref="GoalKind.Renovation"/>.</summary>
    public const string Renovation = "renovation";

    /// <summary>Wire and database value for <see cref="GoalKind.Investing"/>.</summary>
    public const string Investing = "investing";

    /// <summary>Wire and database value for <see cref="GoalKind.Room"/>.</summary>
    public const string Room = "room";

    /// <summary>Wire and database value for <see cref="GoalKind.Purchase"/>.</summary>
    public const string Purchase = "purchase";

    /// <summary>Wire and database value for <see cref="GoalKind.Overview"/>.</summary>
    public const string Overview = "overview";

    /// <summary>Wire and database value for <see cref="GoalKind.Move"/>.</summary>
    public const string Move = "move";

    /// <summary>Wire and database value for <see cref="GoalKind.Other"/>.</summary>
    public const string Other = "other";

    /// <summary>The string the wire and <c>platform.goal.kind</c> both use.</summary>
    public static string WireValue(this GoalKind kind) => kind switch
    {
        GoalKind.Renovation => Renovation,
        GoalKind.Investing => Investing,
        GoalKind.Room => Room,
        GoalKind.Purchase => Purchase,
        GoalKind.Overview => Overview,
        GoalKind.Move => Move,
        GoalKind.Other => Other,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unmapped goal kind."),
    };

    // Throws: [AllowedValues] and goal_kind_chk admit nothing else, so an unknown value is a wiring mistake.
    /// <summary>The kind a request or stored value names.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value names no kind.</exception>
    public static GoalKind Parse(string wireValue)
    {
        foreach (var kind in Enum.GetValues<GoalKind>())
        {
            if (kind.WireValue() == wireValue)
            {
                return kind;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(wireValue), wireValue, "Unknown goal kind.");
    }
}
