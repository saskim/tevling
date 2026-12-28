using System.Globalization;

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

        // With several goals, show the one that is closest to being reached
        (ChallengeMeasurement measurement, double target) = GoalFormatter.GetGoals(progress.Goal)
            .MaxBy(g => GoalFormatter.GetDone(today, g.Measurement) / g.Target);

        return string.Format(
            Loc["TodayProgress"],
            GoalFormatter.GetDone(today, measurement).ToString("0.#"),
            target.ToString("0.#"),
            GoalFormatter.GetUnit(measurement));
    }

    // How close today is to being completed, from 0 to 1
    private static double TodayShare(DailyGoalProgress progress)
    {
        DailyGoalDay? today = progress.Days.FirstOrDefault(d => d.IsToday);

        if (today is null || today.Status == DailyGoalStatus.RestDay) return 0;
        if (today.Status == DailyGoalStatus.Completed) return 1;

        return GoalFormatter.GetGoals(progress.Goal)
            .Max(g => GoalFormatter.GetDone(today, g.Measurement) / g.Target);
    }

    private static string Percent(double share)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Clamp(share, 0, 1) * 100:0.#}%");
    }
}
