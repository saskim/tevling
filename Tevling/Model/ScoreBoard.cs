namespace Tevling.Model;

public record ScoreBoard(IReadOnlyList<AthleteScore> Scores)
{
    public static ScoreBoard FromDailyGoalStandings(IReadOnlyList<DailyGoalStanding> standings)
    {
        return new ScoreBoard(
            [
                .. standings.Select(
                    s => new AthleteScore(
                        s.Athlete.Name,
                        s.Progress.ShareText,
                        (float)(s.Progress.Share ?? 0) * 100)),
            ]);
    }
}
