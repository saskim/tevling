namespace Tevling.Components;

public partial class DailyGoalSummary : ComponentBase
{
    [Inject] private IChallengeService ChallengeService { get; set; } = null!;

    [Parameter] public Challenge Challenge { get; set; } = null!;
    [Parameter] public int AthleteId { get; set; }

    private Challenge? _loadedChallenge;
    private DailyGoalStanding? _standing;
    private int _participants;

    protected override async Task OnParametersSetAsync()
    {
        if (ReferenceEquals(_loadedChallenge, Challenge)) return;

        Challenge challenge = _loadedChallenge = Challenge;
        IReadOnlyList<DailyGoalStanding> standings =
            await ChallengeService.GetDailyGoalStandingsAsync(challenge.Id);

        // The card may have been given another challenge in the meantime
        if (!ReferenceEquals(challenge, Challenge)) return;

        _standing = standings.FirstOrDefault(s => s.Athlete.Id == AthleteId);
        _participants = standings.Count;
    }

    private string TodayText(DailyGoalProgress progress)
    {
        DailyGoalDay? today = progress.Days.FirstOrDefault(d => d.IsToday);

        if (today is null)
        {
            string date = Challenge.GetFirstDate().ToString(Loc["ShortDateFormat"]);
            return string.Format(Loc["StartsOn"], date);
        }

        if (today.Status == DailyGoalStatus.RestDay) return Loc["TodayRestDay"];
        if (today.Status == DailyGoalStatus.Completed) return $"{Loc["GoalReached"]} 🎉";

        (ChallengeMeasurement measurement, double target) = GoalFormatter.GetClosestGoal(today, progress.Goal);

        return string.Format(
            Loc["TodayProgress"],
            GoalFormatter.GetDone(today, measurement).ToString("0.#"),
            target.ToString("0.#"),
            GoalFormatter.GetUnit(measurement));
    }

    private static double TodayShare(DailyGoalProgress progress)
    {
        DailyGoalDay? today = progress.Days.FirstOrDefault(d => d.IsToday);

        return today is null || today.Status == DailyGoalStatus.RestDay
            ? 0
            : GoalFormatter.GetShare(today, progress.Goal);
    }
}
