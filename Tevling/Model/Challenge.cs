using Tevling.Strava;
using Tevling.Utils;

namespace Tevling.Model;

public class Challenge
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset Start { get; set; }
    public DateTimeOffset End { get; set; }
    public ChallengeMeasurement Measurement { get; set; }
    public float? IndividualGoal { get; set; }
    public IList<ActivityType> ActivityTypes { get; set; } = [];
    public DateTimeOffset Created { get; set; }
    public bool IsPrivate { get; set; }

    public int CreatedById { get; set; }
    public Athlete? CreatedBy { get; set; }
    public int? WinnerId { get; set; }
    public Athlete? Winner { get; set; }
    public ICollection<Athlete>? Athletes { get; set; }
    public ICollection<Athlete>? InvitedAthletes { get; set; }
    public IList<ChallengeMeasurement> GoalMeasurements { get; set; } = [];
    public ICollection<ChallengeGoal>? Goals { get; set; }

    // The dates as the creator saw them in the form, regardless of the time zone of the server
    public DateOnly GetFirstDate()
    {
        return DateOnly.FromDateTime(Start.Date);
    }

    // The first day is a training day for everyone, also when its weekday is one of the rest days
    public bool IsRestDay(ICollection<DayOfWeek> restDays, DateOnly date)
    {
        return date != GetFirstDate() && restDays.Contains(date.DayOfWeek);
    }

    public DateOnly GetLastDate()
    {
        return DateOnly.FromDateTime(End.Date);
    }

    public bool HasEnded(DateTimeOffset now)
    {
        return Measurement == ChallengeMeasurement.DailyGoal
            ? now.ToNorwegianDate() > GetLastDate()
            : End <= now;
    }

    public bool IsOutdated(DateTimeOffset now)
    {
        // A daily goal stays one day after it has ended, so the result and the winner can be seen
        return Measurement == ChallengeMeasurement.DailyGoal
            ? now.ToNorwegianDate() > GetLastDate().AddDays(1)
            : End.UtcDateTime.Date < now.UtcDateTime.Date;
    }
}
