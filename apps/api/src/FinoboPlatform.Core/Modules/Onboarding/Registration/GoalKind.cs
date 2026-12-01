using System.Text.Json.Serialization;

namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>What a person wants Finobo's help with, in the order the onboarding purpose step offers it.</summary>
public enum GoalKind
{
    /// <summary>Renovation.</summary>
    [JsonStringEnumMemberName(GoalKinds.Renovation)]
    Renovation,

    /// <summary>Investing.</summary>
    [JsonStringEnumMemberName(GoalKinds.Investing)]
    Investing,

    /// <summary>Room.</summary>
    [JsonStringEnumMemberName(GoalKinds.Room)]
    Room,

    /// <summary>Purchase.</summary>
    [JsonStringEnumMemberName(GoalKinds.Purchase)]
    Purchase,

    /// <summary>Overview.</summary>
    [JsonStringEnumMemberName(GoalKinds.Overview)]
    Overview,

    /// <summary>Move.</summary>
    [JsonStringEnumMemberName(GoalKinds.Move)]
    Move,

    /// <summary>Something else, in the person's own words.</summary>
    [JsonStringEnumMemberName(GoalKinds.Other)]
    Other,
}
