namespace Tevling.Strava;

public static class ActivityTypeExtensions
{
    public static bool HasDistance(this ActivityType type)
    {
        return type is ActivityType.Run or ActivityType.VirtualRun or ActivityType.Walk or ActivityType.Hike
            or ActivityType.Ride or ActivityType.EBikeRide or ActivityType.VirtualRide or ActivityType.Handcycle
            or ActivityType.Velomobile or ActivityType.Wheelchair or ActivityType.NordicSki
            or ActivityType.BackcountrySki or ActivityType.RollerSki or ActivityType.InlineSkate
            or ActivityType.IceSkate or ActivityType.Snowshoe or ActivityType.Swim or ActivityType.Rowing
            or ActivityType.Canoeing or ActivityType.Kayaking or ActivityType.StandUpPaddling;
    }
}
