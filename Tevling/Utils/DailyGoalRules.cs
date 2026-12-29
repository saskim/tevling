using Tevling.Strava;

namespace Tevling.Utils;

public static class DailyGoalRules
{
    public const int MaxRestDays = 3;

    private const int MinutesInADay = 24 * 60;

    public static IReadOnlyList<ActivityType> GetAllowedActivityTypes(Challenge challenge)
    {
        if (challenge.ActivityTypes.Count > 0) return [.. challenge.ActivityTypes];

        bool needsDistance = challenge.GoalMeasurements.All(
            m => m is ChallengeMeasurement.Distance or ChallengeMeasurement.Elevation);

        return [.. Enum.GetValues<ActivityType>().Where(t => !needsDistance || t.HasDistance())];
    }

    public static IReadOnlyList<ChallengeMeasurement> GetSelectableMeasurements(
        Challenge challenge,
        ICollection<ActivityType> types)
    {
        bool hasDistance = types.Any(t => t.HasDistance());

        ChallengeMeasurement[] ordered =
        [
            ChallengeMeasurement.Time,
            ChallengeMeasurement.Distance,
            ChallengeMeasurement.Elevation,
            ChallengeMeasurement.Calories,
        ];

        return
        [
            .. ordered.Where(
                m => challenge.GoalMeasurements.Contains(m) &&
                    (hasDistance || m is ChallengeMeasurement.Time or ChallengeMeasurement.Calories)),
        ];
    }

    // Whether an athlete can switch to these activity types and keep the goal
    public static bool AreValidActivityTypes(
        Challenge challenge,
        ChallengeGoal goal,
        ICollection<ActivityType> types)
    {
        IReadOnlyList<ActivityType> allowedTypes = GetAllowedActivityTypes(challenge);
        IReadOnlyList<ChallengeMeasurement> selectable = GetSelectableMeasurements(challenge, types);

        return types.Count > 0 &&
            types.All(allowedTypes.Contains) &&
            (goal.KilometersPerDay is null || selectable.Contains(ChallengeMeasurement.Distance)) &&
            (goal.MetersElevationPerDay is null || selectable.Contains(ChallengeMeasurement.Elevation));
    }

    public static int CountDays(Challenge challenge, DateOnly today)
    {
        return CountTrainingDays(challenge, [], today);
    }

    public static int CountTrainingDays(Challenge challenge, ICollection<DayOfWeek> restDays, DateOnly today)
    {
        DateOnly start = challenge.GetFirstDate();
        int count = 0;

        for (DateOnly date = today > start ? today : start; date <= challenge.GetLastDate(); date = date.AddDays(1))
        {
            if (!challenge.IsRestDay(restDays, date)) count++;
        }

        return count;
    }

    public static bool IsValid(Challenge challenge, ChallengeGoalFormModel goal, DateOnly today)
    {
        IReadOnlyList<ActivityType> allowedTypes = GetAllowedActivityTypes(challenge);

        if (goal.ActivityTypes.Count == 0 || goal.ActivityTypes.Any(t => !allowedTypes.Contains(t))) return false;
        if (goal.RestDays.Count > MaxRestDays) return false;
        if (CountTrainingDays(challenge, goal.RestDays, today) == 0) return false;

        IReadOnlyList<ChallengeMeasurement> selectable = GetSelectableMeasurements(challenge, goal.ActivityTypes);

        // One entry per goal that is set, with whether its value is within bounds
        List<(ChallengeMeasurement Measurement, bool InRange)> goals = [];

        if (goal.MinutesPerDay is { } minutes)
            goals.Add((ChallengeMeasurement.Time, minutes is > 0 and <= MinutesInADay));

        if (goal.KilometersPerDay is { } kilometers)
        {
            // At most one decimal
            goals.Add((ChallengeMeasurement.Distance,
                float.IsFinite(kilometers) && kilometers > 0 && MathF.Round(kilometers, 1) == kilometers));
        }

        if (goal.MetersElevationPerDay is { } elevation)
            goals.Add((ChallengeMeasurement.Elevation, elevation > 0));

        if (goal.CaloriesPerDay is { } calories)
            goals.Add((ChallengeMeasurement.Calories, calories > 0));

        return goals.Count > 0 && goals.All(g => g.InRange && selectable.Contains(g.Measurement));
    }
}
