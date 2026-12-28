using Tevling.Strava;

namespace Tevling.Model;

public class ChallengeGoalFormModel
{
    public ICollection<ActivityType> ActivityTypes { get; set; } = [];
    public ICollection<DayOfWeek> RestDays { get; set; } = [];
    public int? MinutesPerDay { get; set; }
    public float? KilometersPerDay { get; set; }
    public int? MetersElevationPerDay { get; set; }
    public int? CaloriesPerDay { get; set; }
}
