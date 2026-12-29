using Tevling.Strava;

namespace Tevling.Components;

public partial class GoalActivityTypes : ComponentBase
{
    [Parameter] public Challenge Challenge { get; set; } = null!;
    [Parameter] public ChallengeGoal Goal { get; set; } = null!;
    [Parameter] public bool CanChange { get; set; }
    [Parameter] public EventCallback<ICollection<ActivityType>> OnSave { get; set; }

    // Null when not editing
    private ICollection<ActivityType>? _types;

    private IReadOnlyList<ActivityType> AllowedTypes => DailyGoalRules.GetAllowedActivityTypes(Challenge);

    private bool IsValid => DailyGoalRules.AreValidActivityTypes(Challenge, Goal, _types!);

    private void Edit()
    {
        _types = [.. Goal.ActivityTypes];
    }

    private async Task Save()
    {
        ICollection<ActivityType> types = _types!;
        _types = null;

        await OnSave.InvokeAsync(types);
    }
}
