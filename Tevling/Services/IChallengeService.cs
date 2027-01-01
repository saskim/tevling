using Tevling.Strava;

namespace Tevling.Services;

public interface IChallengeService
{
    Task<Challenge?> GetChallengeByIdAsync(int challengeId, CancellationToken ct = default);

    Task<Challenge[]> GetChallengesAsync(
        int currentAthleteId,
        ChallengeFilter filter,
        Paging? paging = null,
        CancellationToken ct = default);

    IObservable<FeedUpdate<Challenge>> GetChallengeFeed(int athleteId);

    Task<Challenge> CreateChallengeAsync(ChallengeFormModel challenge, CancellationToken ct = default);

    Task<ChallengeTemplate> CreateChallengeTemplateAsync(ChallengeTemplate newChallengeTemplate,
        CancellationToken ct = default);

    Task<ChallengeGroup> CreateChallengeGroupAsync(ChallengeGroup challengeGroup, CancellationToken ct = default);
    Task DeleteChallengeGroupAsync(int challengeGroupId, CancellationToken ct = default);
    Task<ChallengeGroup[]> GetChallengeGroupsAsync(int currentAthleteId, CancellationToken ct = default);
    Task<ChallengeTemplate[]> GetChallengeTemplatesAsync(
        int currentAthleteId,
        CancellationToken ct = default);

    Task DeleteChallengeTemplateAsync(int templateId, CancellationToken ct = default);

    Task<Challenge> UpdateChallengeAsync(
        int challengeId,
        ChallengeFormModel editChallenge,
        CancellationToken ct = default);

    Task<Challenge> JoinChallengeAsync(
        int athleteId,
        int challengeId,
        ChallengeGoalFormModel? goal = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<DailyGoalStanding>> GetDailyGoalStandingsAsync(int challengeId, CancellationToken ct = default);

    // Also returns the goal after the athlete has left the challenge
    Task<ChallengeGoal?> GetGoalAsync(int athleteId, int challengeId, CancellationToken ct = default);

    // The 30 days before today in the given time zone
    Task<Activity[]> GetRecentActivitiesAsync(int athleteId, string timeZoneId, CancellationToken ct = default);

    Task UpdateGoalActivityTypesAsync(
        int athleteId,
        int challengeId,
        ICollection<ActivityType> activityTypes,
        CancellationToken ct = default);

    Task<Challenge> LeaveChallengeAsync(int athleteId, int challengeId, CancellationToken ct = default);

    Task DeleteChallengeAsync(int challengeId, CancellationToken ct = default);

    Task<ScoreBoard> GetScoreBoardAsync(int challengeId, CancellationToken ct = default);

    Task<IReadOnlyList<AthleteTickets>> GetChallengeTicketsAsync(int challengeId, CancellationToken ct = default);

    Task<Athlete?> DrawChallengeWinnerAsync(int challengeId, CancellationToken ct = default);
}
