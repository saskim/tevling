namespace Tevling.Utils;

public static class GoalFormatter
{
    public static string Format(ChallengeMeasurement measurement, double value)
    {
        return measurement switch
        {
            ChallengeMeasurement.Time => $"{value:0} min",
            ChallengeMeasurement.Distance => $"{value:0.#} km",
            ChallengeMeasurement.Elevation => $"{value:0} m",
            ChallengeMeasurement.Calories => $"{value:0} kcal",
            _ => throw new ArgumentOutOfRangeException(nameof(measurement), measurement, null),
        };
    }

    // The daily goals that are set, e.g. "30 min or 3.5 km"
    public static string Format(ChallengeGoal goal, string separator)
    {
        List<string> goals = [];

        if (goal.MinutesPerDay is { } minutes) goals.Add(Format(ChallengeMeasurement.Time, minutes));
        if (goal.KilometersPerDay is { } kilometers) goals.Add(Format(ChallengeMeasurement.Distance, kilometers));
        if (goal.MetersElevationPerDay is { } elevation)
            goals.Add(Format(ChallengeMeasurement.Elevation, elevation));
        if (goal.CaloriesPerDay is { } calories) goals.Add(Format(ChallengeMeasurement.Calories, calories));

        return string.Join($" {separator} ", goals);
    }
}
