using Tevling.Strava;

namespace Tevling.Utils;

public static class DailyGoalCalculator
{
    public static DailyGoalProgress Calculate(
        Challenge challenge,
        ChallengeGoal goal,
        IEnumerable<Activity> activities,
        DateOnly joinedTevling,
        DateOnly today)
    {
        ILookup<DateOnly, Activity> activitiesByDate = activities
            .Where(a => goal.ActivityTypes.Contains(a.Details.Type))
            .ToLookup(a => a.Details.StartDate.ToNorwegianDate());

        DateOnly start = challenge.GetFirstDate();
        DateOnly end = challenge.GetLastDate();
        DateOnly firstDay = joinedTevling > start ? joinedTevling : start;

        List<DailyGoalDay> days = [];
        int completedDays = 0;
        int trainingDays = 0;
        int elapsedTrainingDays = 0;
        int longestStreak = 0;
        int streak = 0;

        for (DateOnly date = start; date <= end; date = date.AddDays(1))
        {
            Activity[] dayActivities = [.. activitiesByDate[date]];
            int seconds = dayActivities.Sum(a => a.Details.MovingTimeInSeconds);
            float meters = dayActivities.Where(a => a.Details.Type.HasDistance()).Sum(a => a.Details.DistanceInMeters);
            float elevation = dayActivities.Sum(a => a.Details.TotalElevationGain);
            float calories = dayActivities.Sum(a => a.Details.Calories);

            // Any one of the goals is enough. Kilometers are rounded to whole meters to avoid float errors.
            bool completed = seconds >= goal.MinutesPerDay * 60 ||
                (goal.KilometersPerDay is { } kilometers && meters >= MathF.Round(kilometers * 1000)) ||
                elevation >= goal.MetersElevationPerDay ||
                calories >= goal.CaloriesPerDay;

            DailyGoalStatus status =
                challenge.IsRestDay(goal.RestDays, date) ? DailyGoalStatus.RestDay
                : completed ? DailyGoalStatus.Completed
                : date < firstDay ? DailyGoalStatus.BeforeJoining
                : date == today ? DailyGoalStatus.Today
                : date < today ? DailyGoalStatus.Missed
                : DailyGoalStatus.Upcoming;

            days.Add(new DailyGoalDay(
                date,
                days.Count + 1,
                status,
                date == today,
                seconds,
                meters,
                elevation,
                calories,
                dayActivities));

            if (status == DailyGoalStatus.RestDay) continue;

            trainingDays++;
            if (date < today || (date == today && completed)) elapsedTrainingDays++;

            streak = status == DailyGoalStatus.Completed ? streak + 1 : 0;
            if (status == DailyGoalStatus.Completed) completedDays++;
            longestStreak = Math.Max(longestStreak, streak);
        }

        return new DailyGoalProgress(
            goal,
            days,
            completedDays,
            trainingDays,
            elapsedTrainingDays,
            longestStreak,
            trainingDays > 0 && completedDays == trainingDays);
    }

    public static IReadOnlyList<DailyGoalStanding> Rank(IEnumerable<DailyGoalStanding> standings)
    {
        return
        [
            .. standings
                .OrderByDescending(s => s.Progress.Share.HasValue)
                .ThenByDescending(s => s.Progress.Share)
                .ThenByDescending(s => s.Progress.Share.HasValue ? s.Progress.LongestStreak : 0)
                .ThenBy(s => s.Athlete.Name, StringComparer.CurrentCulture),
        ];
    }
}
