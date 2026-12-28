using System.Globalization;
using Tevling.Strava;

namespace Tevling.Components;

public partial class JoinDailyGoal : ComponentBase
{
    [Inject] private IChallengeService ChallengeService { get; set; } = null!;
    [Inject] private TimeProvider TimeProvider { get; set; } = null!;

    [Parameter] public Challenge Challenge { get; set; } = null!;
    [Parameter] public int AthleteId { get; set; }

    // Null when the choices do not make a valid goal
    [Parameter] public EventCallback<ChallengeGoalFormModel?> GoalChanged { get; set; }

    // Raised when the athlete has joined before, and thus cannot choose again
    [Parameter] public EventCallback StoredGoalFound { get; set; }

    private static readonly DayOfWeek[] WeekDays =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday,
        DayOfWeek.Saturday, DayOfWeek.Sunday,
    ];

    private readonly HashSet<DayOfWeek> _restDays = [];
    private readonly HashSet<ChallengeMeasurement> _units = [];
    private readonly Dictionary<ChallengeMeasurement, OwnGoal> _ownGoals = [];

    private bool _loading = true;
    private ChallengeGoal? _storedGoal;
    private Activity[] _activities = [];
    private IReadOnlyList<ActivityType> _allowedTypes = [];
    private ICollection<ActivityType> _types = [];
    private GoalSuggestions? _suggestions;
    private GoalSuggestionLevel? _pickedLevel;
    private bool _own;
    private DateOnly _today;
    private int _trainingDays;
    private ChallengeGoalFormModel? _goal;

    private IReadOnlyList<ChallengeMeasurement> Selectable =>
        DailyGoalRules.GetSelectableMeasurements(Challenge, _types);

    private IReadOnlyList<ChallengeMeasurement> Units => [.. Selectable.Where(_units.Contains)];

    // All allowed types when the creator has limited them, otherwise those the athlete has done lately
    private IEnumerable<ActivityType> QuickTypes =>
        (Challenge.ActivityTypes.Count > 0
            ? _allowedTypes
            : _allowedTypes.Where(t => _activities.Any(a => a.Details.Type == t)))
        .Where(t => !_types.Contains(t));

    private GoalSuggestionLevel SelectedLevel =>
        _suggestions!.Options.Any(o => o.Level == _pickedLevel) ? _pickedLevel!.Value : _suggestions.Default;

    private string GoalText => string.Join(
        $" {Loc["Or"]} ",
        Units.Select(m => GoalFormatter.Format(m, CurrentValue(m)!.Value)));

    private string TypeNames
    {
        get
        {
            string[] names = [.. _types.Select(ActivityTypeTranslator.Translate)];
            return names.Length < 2
                ? string.Concat(names)
                : $"{string.Join(", ", names[..^1])} {Loc["Or"]} {names[^1]}";
        }
    }

    private string RecentAverage
    {
        get
        {
            // The averages of the suggestions are adjusted for rest days; show what the athlete actually did
            int days = DailyGoalRules.CountDays(Challenge, _today);
            double restDayFactor = _trainingDays > 0 ? (double)days / _trainingDays : 1;

            return string.Join(
                $" {Loc["And"]} ",
                Units.Select(m => GoalFormatter.Format(m, _suggestions!.Averages[m] / restDayFactor)));
        }
    }

    // Worth telling while the first day is still ahead and falls on a chosen rest day
    private bool ShowFirstDayInfo(ICollection<DayOfWeek> restDays)
    {
        DateOnly first = Challenge.StartDate;
        return _today <= first && restDays.Contains(first.DayOfWeek);
    }

    protected override async Task OnInitializedAsync()
    {
        _today = Challenge.GetDate(TimeProvider.GetUtcNow());
        _allowedTypes = DailyGoalRules.GetAllowedActivityTypes(Challenge);
        _storedGoal = await ChallengeService.GetGoalAsync(AthleteId, Challenge.Id);

        if (_storedGoal != null)
        {
            await StoredGoalFound.InvokeAsync();
            await GoalChanged.InvokeAsync(
                new ChallengeGoalFormModel
                {
                    ActivityTypes = [.. _storedGoal.ActivityTypes],
                    RestDays = [.. _storedGoal.RestDays],
                    MinutesPerDay = _storedGoal.MinutesPerDay,
                    KilometersPerDay = _storedGoal.KilometersPerDay,
                    MetersElevationPerDay = _storedGoal.MetersElevationPerDay,
                    CaloriesPerDay = _storedGoal.CaloriesPerDay,
                });
            _loading = false;
            return;
        }

        _activities = await ChallengeService.GetRecentActivitiesAsync(AthleteId, Challenge.TimeZoneId);
        _loading = false;

        // With only one type to choose from, there is nothing to choose
        await SetTypes(_allowedTypes.Count == 1 ? [.. _allowedTypes] : []);
    }

    private Task SetTypes(ICollection<ActivityType> types)
    {
        _types = types;

        _units.IntersectWith(Selectable);
        if (_units.Count == 0 && Selectable.Count > 0) _units.Add(Selectable[0]);

        return Update();
    }

    private Task SetRestDay(DayOfWeek day, bool selected)
    {
        if (selected) _restDays.Add(day);
        else _restDays.Remove(day);

        return Update();
    }

    private Task SetUnit(ChallengeMeasurement measurement, bool selected)
    {
        if (selected) _units.Add(measurement);
        else _units.Remove(measurement);

        return Update();
    }

    private Task PickLevel(GoalSuggestionLevel level)
    {
        _own = false;
        _pickedLevel = level;

        return Update();
    }

    private Task PickOwn()
    {
        _own = true;

        return Update();
    }

    private Task SetPercent(ChallengeMeasurement measurement, object? input)
    {
        OwnGoal own = _ownGoals[measurement];
        own.Percent = Parse(input);
        own.FromPercent = true;
        if (own.Percent is null) own.Value = null;

        return Update();
    }

    private Task SetValue(ChallengeMeasurement measurement, object? input)
    {
        OwnGoal own = _ownGoals[measurement];
        own.Value = Parse(input);
        own.FromPercent = false;

        return Update();
    }

    // Recalculates everything that depends on the choices, and tells the parent about the goal
    private Task Update()
    {
        _trainingDays = DailyGoalRules.CountTrainingDays(Challenge, _restDays, _today);
        _suggestions = Units.Count == 0
            ? null
            : GoalSuggester.Suggest(
                _activities,
                _types,
                Units,
                DailyGoalRules.CountDays(Challenge, _today),
                _trainingDays);

        if (_own && _suggestions != null) UpdateOwnGoals(_suggestions);

        _goal = BuildGoal();

        return GoalChanged.InvokeAsync(_goal);
    }

    // Keeps the field the athlete has not typed in up to date
    private void UpdateOwnGoals(GoalSuggestions suggestions)
    {
        foreach (ChallengeMeasurement measurement in Units)
        {
            double average = suggestions.Averages[measurement];

            if (!_ownGoals.TryGetValue(measurement, out OwnGoal? own))
            {
                own = new OwnGoal { Percent = average > 0 ? 10 : null, FromPercent = average > 0 };
                _ownGoals[measurement] = own;
            }

            if (!own.FromPercent)
                own.Percent = own.Value is { } value ? GoalSuggester.ToPercent(average, value) : null;
            else if (own.Percent is { } percent && average > 0)
                own.Value = GoalSuggester.FromPercent(measurement, average, percent);
        }
    }

    private double? CurrentValue(ChallengeMeasurement measurement)
    {
        return _own
            ? _ownGoals[measurement].Value
            : _suggestions!.Options.Single(o => o.Level == SelectedLevel).Goals[measurement];
    }

    private ChallengeGoalFormModel? BuildGoal()
    {
        if (_suggestions is null) return null;

        ChallengeGoalFormModel goal = new() { ActivityTypes = [.. _types], RestDays = [.. _restDays] };

        foreach (ChallengeMeasurement measurement in Units)
        {
            if (CurrentValue(measurement) is not { } value) return null;

            switch (measurement)
            {
                case ChallengeMeasurement.Time:
                    goal.MinutesPerDay = ToWholeNumber(value);
                    break;
                case ChallengeMeasurement.Distance:
                    goal.KilometersPerDay = (float)Math.Round(value, 1, MidpointRounding.AwayFromZero);
                    break;
                case ChallengeMeasurement.Elevation:
                    goal.MetersElevationPerDay = ToWholeNumber(value);
                    break;
                case ChallengeMeasurement.Calories:
                    goal.CaloriesPerDay = ToWholeNumber(value);
                    break;
            }
        }

        return DailyGoalRules.IsValid(Challenge, goal, _today) ? goal : null;
    }

    private string LevelName(GoalSuggestionLevel level)
    {
        return (level, _suggestions!.LittleData) switch
        {
            (GoalSuggestionLevel.SameLevel, true) => "EasyStart",
            (GoalSuggestionLevel.SlightIncrease, true) => "SlightlyMore",
            (GoalSuggestionLevel.MoreIncrease, true) => "EvenMore",
            _ => level.ToString(),
        };
    }

    private string FormatValues(GoalSuggestion option, int days)
    {
        return string.Join(
            $" {Loc["Or"]} ",
            Units.Select(m => GoalFormatter.Format(m, option.Goals[m] * days)));
    }

    private static string UnitLabel(ChallengeMeasurement measurement)
    {
        return GoalFormatter.Format(measurement, 0).Split(' ')[^1];
    }

    private static string DayName(DayOfWeek day)
    {
        return CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(day);
    }

    private static int ToWholeNumber(double value)
    {
        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static string? Invariant(double? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture);
    }

    private static double? Parse(object? input)
    {
        return double.TryParse(input?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? value
            : null;
    }

    private sealed class OwnGoal
    {
        public double? Percent { get; set; }
        public double? Value { get; set; }
        public bool FromPercent { get; set; }
    }
}
