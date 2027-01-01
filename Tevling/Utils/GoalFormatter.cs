using System.Globalization;

namespace Tevling.Utils;

public static class GoalFormatter
{
    public static string Format(ChallengeMeasurement measurement, double value)
    {
        return $"{value.ToString(measurement == ChallengeMeasurement.Distance ? "0.#" : "0")} {GetUnit(measurement)}";
    }

    // The daily goals that are set, e.g. "30 min or 3.5 km"
    public static string Format(ChallengeGoal goal, string separator)
    {
        return string.Join($" {separator} ", GetGoals(goal).Select(g => Format(g.Measurement, g.Target)));
    }

    public static string GetUnit(ChallengeMeasurement measurement)
    {
        return measurement switch
        {
            ChallengeMeasurement.Time => "min",
            ChallengeMeasurement.Distance => "km",
            ChallengeMeasurement.Elevation => "m",
            ChallengeMeasurement.Calories => "kcal",
            _ => throw new ArgumentOutOfRangeException(nameof(measurement), measurement, null),
        };
    }

    public static IReadOnlyList<(ChallengeMeasurement Measurement, double Target)> GetGoals(ChallengeGoal goal)
    {
        List<(ChallengeMeasurement, double)> goals = [];

        if (goal.MinutesPerDay is { } minutes) goals.Add((ChallengeMeasurement.Time, minutes));
        if (goal.KilometersPerDay is { } kilometers)
            goals.Add((ChallengeMeasurement.Distance, Math.Round(kilometers, 1)));
        if (goal.MetersElevationPerDay is { } elevation) goals.Add((ChallengeMeasurement.Elevation, elevation));
        if (goal.CaloriesPerDay is { } calories) goals.Add((ChallengeMeasurement.Calories, calories));

        return goals;
    }

    // With several goals, the one that is closest to being reached
    public static (ChallengeMeasurement Measurement, double Target) GetClosestGoal(
        DailyGoalDay day,
        ChallengeGoal goal)
    {
        return GetGoals(goal).MaxBy(g => GetDone(day, g.Measurement) / g.Target);
    }

    // How close the day is to being completed, from 0 to 1
    public static double GetShare(DailyGoalDay day, ChallengeGoal goal)
    {
        if (day.Status == DailyGoalStatus.Completed) return 1;

        (ChallengeMeasurement measurement, double target) = GetClosestGoal(day, goal);

        return Math.Min(GetDone(day, measurement) / target, 1);
    }

    public static string ToCssPercent(double share)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{share * 100:0.#}%");
    }

    // Rounded down, so that a goal is not shown as reached before it is
    public static double GetDone(DailyGoalDay day, ChallengeMeasurement measurement)
    {
        return measurement switch
        {
            ChallengeMeasurement.Time => day.Seconds / 60,
            ChallengeMeasurement.Distance => Math.Floor(day.Meters / 100.0) / 10,
            ChallengeMeasurement.Elevation => Math.Floor(day.MetersElevation),
            ChallengeMeasurement.Calories => Math.Floor(day.Calories),
            _ => throw new ArgumentOutOfRangeException(nameof(measurement), measurement, null),
        };
    }
}
