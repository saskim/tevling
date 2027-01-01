using Tevling.Strava;

namespace Tevling.Components;

public partial class DailyGoalCalendar : ComponentBase
{
    [Parameter] public Challenge Challenge { get; set; } = null!;
    [Parameter] public DailyGoalProgress Progress { get; set; } = null!;
    [Parameter] public int Placement { get; set; }
    [Parameter] public int Participants { get; set; }
    [Parameter] public bool IsAdvent { get; set; }
    [Parameter] public bool CanLeave { get; set; }
    [Parameter] public EventCallback OnLeave { get; set; }
    [Parameter] public EventCallback<ICollection<ActivityType>> OnActivityTypesChanged { get; set; }

    private int? _selectedNumber;

    // The chosen day, otherwise today, otherwise the day closest to today
    private DailyGoalDay Selected =>
        Progress.Days.FirstOrDefault(d => d.Number == _selectedNumber) ??
        Progress.Days.FirstOrDefault(d => d.IsToday) ??
        (Progress.Days[0].Status == DailyGoalStatus.Upcoming ? Progress.Days[0] : Progress.Days[^1]);

    private string CssClass(DailyGoalDay day)
    {
        string status = day.Status.ToString().ToLowerInvariant();
        string today = day.IsToday ? " today" : "";
        string selected = day.Number == Selected.Number ? " selected" : "";

        // The status Today has the same class as the day being today
        return (day.Status == DailyGoalStatus.Today ? "" : status) + today + selected;
    }

    private string StatusName(DailyGoalStatus status)
    {
        return Loc[status.ToString()];
    }

    private string Caption(DailyGoalDay day)
    {
        if (day.Status is DailyGoalStatus.BeforeJoining or DailyGoalStatus.RestDay)
            return StatusName(day.Status);
        if (day.Status == DailyGoalStatus.Upcoming) return string.Empty;
        if (day.Status == DailyGoalStatus.Missed && day.Activities.Count == 0) return Loc["NoActivities"];

        ChallengeMeasurement measurement = GoalFormatter.GetClosestGoal(day, Progress.Goal).Measurement;

        return GoalFormatter.Format(measurement, GoalFormatter.GetDone(day, measurement));
    }

    private string AriaLabel(DailyGoalDay day)
    {
        string label = $"{string.Format(Loc["Day"], day.Number)}, {ShortDate(day.Date)}, {StatusName(day.Status)}";
        string caption = Caption(day);

        return caption.Length == 0 || caption == StatusName(day.Status) ? label : $"{label}, {caption}";
    }

    private string ShortDate(DateOnly date)
    {
        return date.ToString(Loc["ShortDateFormat"]);
    }

    private static string ActivityValues(Activity activity)
    {
        string time = GoalFormatter.Format(
            ChallengeMeasurement.Time,
            activity.Details.MovingTimeInSeconds / 60);

        if (activity.Details.DistanceInMeters <= 0) return time;

        string distance = GoalFormatter.Format(
            ChallengeMeasurement.Distance,
            activity.Details.DistanceInMeters / 1000);

        return $"{distance} · {time}";
    }

    private string Remaining(DailyGoalDay day)
    {
        return string.Join(
            $" {Loc["Or"]} ",
            GoalFormatter.GetGoals(Progress.Goal).Select(
                g => GoalFormatter.Format(g.Measurement, g.Target - GoalFormatter.GetDone(day, g.Measurement))));
    }
}
