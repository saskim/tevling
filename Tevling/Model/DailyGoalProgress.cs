namespace Tevling.Model;

public enum DailyGoalStatus
{
    RestDay,
    Completed,
    BeforeJoining,
    Today,
    Missed,
    Upcoming,
}

public record DailyGoalDay(
    DateOnly Date,
    int Number,
    DailyGoalStatus Status,
    bool IsToday,
    int Seconds,
    float Meters,
    float MetersElevation,
    float Calories,
    IReadOnlyList<Activity> Activities);

public record DailyGoalProgress(
    ChallengeGoal Goal,
    IReadOnlyList<DailyGoalDay> Days,
    int CompletedDays,
    int TrainingDays,
    int ElapsedTrainingDays,
    int LongestStreak,
    bool CompletedEveryDay)
{
    public double? Share => ElapsedTrainingDays == 0 ? null : (double)CompletedDays / ElapsedTrainingDays;

    public string ShareText => Share is { } share
        ? $"{Math.Round(share * 100, MidpointRounding.AwayFromZero)} %"
        : "–";
}
