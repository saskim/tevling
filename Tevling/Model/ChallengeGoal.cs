using Tevling.Strava;

namespace Tevling.Model;

public class ChallengeGoal
{
    public int Id { get; set; }
    public int ChallengeId { get; set; }
    public int AthleteId { get; set; }
    public IList<ActivityType> ActivityTypes { get; set; } = [];
    public IList<DayOfWeek> RestDays { get; set; } = [];
    public int? MinutesPerDay { get; set; }
    public float? KilometersPerDay { get; set; }
    public int? MetersElevationPerDay { get; set; }
    public int? CaloriesPerDay { get; set; }
}
