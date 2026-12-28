using Tevling.Strava;

namespace Tevling.Utils;

public static class GoalSuggester
{
    private const int HistoryDays = 30;

    public static GoalSuggestions Suggest(
        IEnumerable<Activity> activities,
        ICollection<ActivityType> types,
        IReadOnlyList<ChallengeMeasurement> measurements,
        int days,
        int trainingDays)
    {
        Activity[] relevant = [.. activities.Where(a => types.Contains(a.Details.Type))];

        // Spread the same weekly amount over the days that are left after rest days
        double restDayFactor = trainingDays > 0 ? (double)days / trainingDays : 1;

        Dictionary<ChallengeMeasurement, double> averages = measurements.ToDictionary(
            m => m,
            m => Sum(relevant, m) / HistoryDays);

        HashSet<ChallengeMeasurement> little =
            [.. measurements.Where(m => averages[m] < GetUnit(m).EasyStart[0])];

        List<GoalSuggestion> options =
        [
            .. new[] { (GoalSuggestionLevel.SameLevel, 1.0), (GoalSuggestionLevel.SlightIncrease, 1.1),
                    (GoalSuggestionLevel.MoreIncrease, 1.2) }
                .Select(
                    (level, index) => new GoalSuggestion(
                        level.Item1,
                        measurements.ToDictionary(
                            m => m,
                            m => little.Contains(m)
                                ? GetUnit(m).EasyStart[index]
                                : RoundUp(averages[m] * restDayFactor * level.Item2, GetUnit(m).SuggestionStep)))),
        ];

        // Show equal suggestions only once, keeping the slight increase
        GoalSuggestion slight = options[1];
        options.RemoveAll(o => o != slight && o.Goals.All(g => slight.Goals[g.Key] == g.Value));

        bool littleData = measurements.Count > 0 && little.Contains(measurements[0]);

        return new GoalSuggestions(
            relevant.Length > 0,
            littleData,
            averages.ToDictionary(a => a.Key, a => a.Value * restDayFactor),
            options,
            littleData ? GoalSuggestionLevel.SameLevel : GoalSuggestionLevel.SlightIncrease);
    }

    public static double FromPercent(ChallengeMeasurement measurement, double average, double percent)
    {
        double step = GetUnit(measurement).OwnGoalStep;
        double value = Math.Round(average * (1 + percent / 100) / step, MidpointRounding.AwayFromZero);

        // Divide by the inverse to get 4.6 rather than 4.6000000000000005
        return Math.Max(value, 1) / Math.Round(1 / step);
    }

    public static double? ToPercent(double average, double goal)
    {
        return average == 0 ? null : Math.Round((goal / average - 1) * 100, MidpointRounding.AwayFromZero);
    }

    private static double RoundUp(double value, double step)
    {
        // Without the margin, 50 * 1.1 would be rounded up to 60
        return Math.Ceiling(value / step - 1e-9) * step;
    }

    private static double Sum(Activity[] activities, ChallengeMeasurement measurement)
    {
        return measurement switch
        {
            ChallengeMeasurement.Time => activities.Sum(a => a.Details.MovingTimeInSeconds) / 60.0,
            ChallengeMeasurement.Distance =>
                activities.Where(a => a.Details.Type.HasDistance()).Sum(a => (double)a.Details.DistanceInMeters) / 1000,
            ChallengeMeasurement.Elevation => activities.Sum(a => (double)a.Details.TotalElevationGain),
            ChallengeMeasurement.Calories => activities.Sum(a => (double)a.Details.Calories),
            _ => throw new ArgumentOutOfRangeException(nameof(measurement), measurement, null),
        };
    }

    // EasyStart replaces the suggestions when the average is below its first value
    private static (double SuggestionStep, double OwnGoalStep, double[] EasyStart) GetUnit(
        ChallengeMeasurement measurement)
    {
        return measurement switch
        {
            ChallengeMeasurement.Time => (5, 1, [15, 20, 25]),
            ChallengeMeasurement.Distance => (0.5, 0.1, [1, 2, 3]),
            ChallengeMeasurement.Elevation => (10, 1, [20, 40, 60]),
            ChallengeMeasurement.Calories => (10, 1, [100, 150, 200]),
            _ => throw new ArgumentOutOfRangeException(nameof(measurement), measurement, null),
        };
    }
}
