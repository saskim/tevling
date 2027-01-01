using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Tevling.Model;
using Tevling.Strava;
using Xunit;

namespace Tevling.Utils;

public class DailyGoalRulesTests
{
    private static readonly DateOnly s_today = new(2026, 12, 14);

    [Fact]
    public void CountDays_should_count_from_today_or_from_start()
    {
        DailyGoalRules.CountDays(Challenge(), s_today).ShouldBe(11);
        DailyGoalRules.CountDays(Challenge(), new DateOnly(2026, 11, 30)).ShouldBe(24);
    }

    [Fact]
    public void CountTrainingDays_should_exclude_rest_days()
    {
        DailyGoalRules.CountTrainingDays(Challenge(), [DayOfWeek.Sunday], s_today).ShouldBe(10);
    }

    // 1 December 2026 is a Tuesday
    [Fact]
    public void CountTrainingDays_should_count_the_first_day_even_on_a_rest_day()
    {
        DailyGoalRules.CountTrainingDays(Challenge(), [DayOfWeek.Tuesday], new DateOnly(2026, 11, 30)).ShouldBe(21);
        DailyGoalRules.CountTrainingDays(Challenge(), [DayOfWeek.Tuesday], new DateOnly(2026, 12, 2)).ShouldBe(20);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void IsValid_should_always_allow_joining_a_one_day_challenge(int daysFromStart)
    {
        Challenge challenge = Challenge();
        challenge.End = ChallengePeriod.GetEnd(challenge.StartDate, challenge.TimeZoneId);
        ChallengeGoalFormModel goal = Goal(minutes: 30);
        goal.RestDays = [DayOfWeek.Tuesday];

        DailyGoalRules.IsValid(challenge, goal, new DateOnly(2026, 12, 1).AddDays(daysFromStart)).ShouldBeTrue();
    }

    [Fact]
    public void GetAllowedActivityTypes_should_allow_all_types_when_not_restricted()
    {
        DailyGoalRules.GetAllowedActivityTypes(Challenge()).ShouldBe(Enum.GetValues<ActivityType>());
    }

    [Fact]
    public void GetAllowedActivityTypes_should_only_allow_types_with_distance_when_goals_need_distance()
    {
        Challenge challenge = Challenge(ChallengeMeasurement.Distance, ChallengeMeasurement.Elevation);

        IReadOnlyList<ActivityType> types = DailyGoalRules.GetAllowedActivityTypes(challenge);

        types.ShouldContain(ActivityType.Run);
        types.ShouldNotContain(ActivityType.Yoga);
        types.ShouldAllBe(t => t.HasDistance());
    }

    [Fact]
    public void GetAllowedActivityTypes_should_only_return_restricted_list()
    {
        Challenge challenge = Challenge();
        challenge.ActivityTypes = [ActivityType.Walk, ActivityType.NordicSki];

        DailyGoalRules.GetAllowedActivityTypes(challenge).ShouldBe([ActivityType.Walk, ActivityType.NordicSki]);
    }

    [Theory]
    [InlineData(ActivityType.Yoga, new[] { ChallengeMeasurement.Time, ChallengeMeasurement.Calories })]
    [InlineData(
        ActivityType.Run,
        new[]
        {
            ChallengeMeasurement.Time, ChallengeMeasurement.Distance, ChallengeMeasurement.Elevation,
            ChallengeMeasurement.Calories,
        })]
    public void GetSelectableMeasurements_should_require_distance_types(
        ActivityType type,
        ChallengeMeasurement[] expected)
    {
        Challenge challenge = Challenge(
            ChallengeMeasurement.Calories,
            ChallengeMeasurement.Elevation,
            ChallengeMeasurement.Distance,
            ChallengeMeasurement.Time);

        DailyGoalRules.GetSelectableMeasurements(challenge, [type]).ShouldBe(expected);
    }

    [Theory]
    [InlineData(30, null, null, null)]
    [InlineData(30, 3.5f, null, null)]
    [InlineData(null, 47.3f, null, null)]
    [InlineData(null, null, 150, null)]
    [InlineData(null, null, null, 200)]
    public void IsValid_should_accept_goals_in_allowed_units(
        int? minutes,
        float? kilometers,
        int? elevation,
        int? calories)
    {
        ChallengeGoalFormModel goal = Goal(minutes, kilometers, elevation, calories);
        Challenge challenge = Challenge(
            ChallengeMeasurement.Time,
            ChallengeMeasurement.Distance,
            ChallengeMeasurement.Elevation,
            ChallengeMeasurement.Calories);

        DailyGoalRules.IsValid(challenge, goal, s_today).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, null, null, null)]
    [InlineData(1441, null, null, null)]
    [InlineData(null, 0f, null, null)]
    [InlineData(null, 3.55f, null, null)]
    [InlineData(null, float.NaN, null, null)]
    [InlineData(null, float.PositiveInfinity, null, null)]
    [InlineData(null, null, null, null)]
    [InlineData(null, null, 0, null)]
    [InlineData(null, null, -1, null)]
    [InlineData(null, null, null, 0)]
    [InlineData(null, null, null, -1)]
    public void IsValid_should_reject_invalid_goals(int? minutes, float? kilometers, int? elevation, int? calories)
    {
        ChallengeGoalFormModel goal = Goal(minutes, kilometers, elevation, calories);
        Challenge challenge = Challenge(
            ChallengeMeasurement.Time,
            ChallengeMeasurement.Distance,
            ChallengeMeasurement.Elevation,
            ChallengeMeasurement.Calories);

        DailyGoalRules.IsValid(challenge, goal, s_today).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_should_reject_missing_or_disallowed_activity_types()
    {
        Challenge challenge = Challenge();
        challenge.ActivityTypes = [ActivityType.Run];
        ChallengeGoalFormModel none = Goal(30);
        none.ActivityTypes = [];
        ChallengeGoalFormModel disallowed = Goal(30);
        disallowed.ActivityTypes = [ActivityType.Run, ActivityType.Yoga];

        DailyGoalRules.IsValid(challenge, none, s_today).ShouldBeFalse();
        DailyGoalRules.IsValid(challenge, disallowed, s_today).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_should_reject_too_many_rest_days()
    {
        ChallengeGoalFormModel goal = Goal(30);
        goal.RestDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

        DailyGoalRules.IsValid(Challenge(), goal, s_today).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_should_reject_goal_without_remaining_training_days()
    {
        ChallengeGoalFormModel goal = Goal(30);
        goal.RestDays = [DayOfWeek.Thursday];

        DailyGoalRules.IsValid(Challenge(), goal, new DateOnly(2026, 12, 24)).ShouldBeFalse();
        DailyGoalRules.IsValid(Challenge(), Goal(30), new DateOnly(2026, 12, 25)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null, 3.5f, null, null)]
    [InlineData(null, null, 100, null)]
    [InlineData(null, null, null, 100)]
    public void IsValid_should_reject_goal_in_unit_not_allowed_by_creator(
        int? minutes,
        float? kilometers,
        int? elevation,
        int? calories)
    {
        ChallengeGoalFormModel goal = Goal(minutes, kilometers, elevation, calories);

        DailyGoalRules.IsValid(Challenge(), goal, s_today).ShouldBeFalse();
    }

    [Theory]
    [InlineData(3.5f, null)]
    [InlineData(null, 100)]
    public void IsValid_should_reject_distance_goals_without_distance_types(float? kilometers, int? elevation)
    {
        Challenge challenge = Challenge(
            ChallengeMeasurement.Time,
            ChallengeMeasurement.Distance,
            ChallengeMeasurement.Elevation);
        ChallengeGoalFormModel goal = Goal(null, kilometers, elevation);
        goal.ActivityTypes = [ActivityType.Yoga];

        DailyGoalRules.IsValid(challenge, goal, s_today).ShouldBeFalse();
    }

    private static Challenge Challenge(params ChallengeMeasurement[] measurements)
    {
        return new Challenge
        {
            Measurement = ChallengeMeasurement.DailyGoal,
            Start = ChallengePeriod.GetStart(new DateOnly(2026, 12, 1), ChallengePeriod.DefaultTimeZoneId),
            End = ChallengePeriod.GetEnd(new DateOnly(2026, 12, 24), ChallengePeriod.DefaultTimeZoneId),
            GoalMeasurements = measurements.Length > 0 ? measurements : [ChallengeMeasurement.Time],
        };
    }

    private static ChallengeGoalFormModel Goal(
        int? minutes = null,
        float? kilometers = null,
        int? elevation = null,
        int? calories = null)
    {
        return new ChallengeGoalFormModel
        {
            ActivityTypes = [ActivityType.Run],
            MinutesPerDay = minutes,
            KilometersPerDay = kilometers,
            MetersElevationPerDay = elevation,
            CaloriesPerDay = calories,
        };
    }
}
