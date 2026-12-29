using Tevling.Strava;

namespace Tevling.Pages;

public partial class ChallengeDetails : ComponentBase
{
    private const string CalendarTab = "calendar";
    private const string LeaderboardTab = "leaderboard";

    [Inject] private IAuthenticationService AuthenticationService { get; set; } = null!;
    [Inject] private IChallengeService ChallengeService { get; set; } = null!;
    [Inject] private NavigationManager NavigationManager { get; set; } = null!;
    [Inject] private TimeProvider TimeProvider { get; set; } = null!;

    [Parameter] public int Id { get; set; }
    [SupplyParameterFromQuery] public string? Tab { get; set; }

    private bool _loaded;
    private bool _changeRejected;
    private int _athleteId;
    private string _tab = CalendarTab;
    private Challenge? _challenge;
    private IReadOnlyList<DailyGoalStanding> _standings = [];

    private DailyGoalStanding? Own => _standings.FirstOrDefault(s => s.Athlete.Id == _athleteId);
    private int Placement => _standings.TakeWhile(s => s.Athlete.Id != _athleteId).Count() + 1;

    private string GoalSubtitle => Own is { } own
        ? $" · {string.Format(Loc["PerDay"], GoalFormatter.Format(own.Progress.Goal, Loc["Or"]))}"
        : string.Empty;

    // Nobody can join an ended challenge, so leaving it could not be undone
    private bool CanLeave => _challenge?.HasEnded(TimeProvider.GetUtcNow()) == false;

    // 1.-24. December
    private bool IsAdvent => _challenge is not null &&
        _challenge.GetFirstDate() is { Month: 12, Day: 1 } first &&
        _challenge.GetLastDate() == first.AddDays(23);

    protected override async Task OnParametersSetAsync()
    {
        _tab = Tab == LeaderboardTab ? LeaderboardTab : CalendarTab;
        _athleteId = (await AuthenticationService.GetCurrentAthleteAsync()).Id;
        if (_challenge?.Id != Id) _changeRejected = false;

        await Load();
    }

    private async Task Load()
    {
        Challenge? challenge = await ChallengeService.GetChallengeByIdAsync(Id);
        _challenge = challenge != null && CanSee(challenge) ? challenge : null;
        _standings = _challenge is null ? [] : await ChallengeService.GetDailyGoalStandingsAsync(Id);
        _loaded = true;
    }

    private bool CanSee(Challenge challenge)
    {
        return challenge.Measurement == ChallengeMeasurement.DailyGoal &&
            (!challenge.IsPrivate ||
                challenge.CreatedById == _athleteId ||
                challenge.Athletes?.Any(a => a.Id == _athleteId) == true ||
                challenge.InvitedAthletes?.Any(a => a.Id == _athleteId) == true);
    }

    private string TabName(string tab)
    {
        return Loc[tab == CalendarTab ? "MyCalendar" : "Leaderboard"];
    }

    private async Task ChangeActivityTypes(ICollection<ActivityType> types)
    {
        int challengeId = Id;

        try
        {
            await ChallengeService.UpdateGoalActivityTypesAsync(_athleteId, challengeId, types);
            _changeRejected = false;
        }
        catch (InvalidOperationException)
        {
            // Ended or left since the page was opened; reloading shows the current state
            _changeRejected = challengeId == Id;
        }

        await Load();
    }

    private async Task Leave()
    {
        await ChallengeService.LeaveChallengeAsync(_athleteId, Id);
        NavigationManager.NavigateTo("challenges");
    }
}
