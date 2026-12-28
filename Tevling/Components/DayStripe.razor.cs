namespace Tevling.Components;

public partial class DayStripe : ComponentBase
{
    [Parameter] public IReadOnlyList<DailyGoalDay> Days { get; set; } = [];
    [Parameter] public string Label { get; set; } = string.Empty;
}
