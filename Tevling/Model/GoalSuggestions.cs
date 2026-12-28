namespace Tevling.Model;

public enum GoalSuggestionLevel
{
    SameLevel,
    SlightIncrease,
    MoreIncrease,
}

public record GoalSuggestion(GoalSuggestionLevel Level, IReadOnlyDictionary<ChallengeMeasurement, double> Goals);

public record GoalSuggestions(
    bool HasActivities,
    bool LittleData,
    IReadOnlyDictionary<ChallengeMeasurement, double> Averages,
    IReadOnlyList<GoalSuggestion> Options,
    GoalSuggestionLevel Default);
