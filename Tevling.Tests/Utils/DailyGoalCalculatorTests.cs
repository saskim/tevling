using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Tevling.Model;
using Tevling.Strava;
using Xunit;

namespace Tevling.Utils;

public class DailyGoalCalculatorTests
{
    private static readonly DateOnly s_today = new(2026, 12, 14);
    private static readonly DateOnly s_joinedTevling = new(2026, 1, 1);

    [Fact]
    public void Calculate_should_sum_activities_on_same_day()
    {
        DailyGoalProgress progress = Calculate([Activity(3, 900), Activity(3, 900)]);

        progress.Days[2].Status.ShouldBe(DailyGoalStatus.Completed);
        progress.Days[2].Seconds.ShouldBe(1800);
        progress.Days[2].Activities.Count.ShouldBe(2);
    }

    [Fact]
    public void Calculate_should_not_complete_day_below_goal()
    {
        DailyGoalProgress progress = Calculate([Activity(3, 1799), Activity(4, 1800)]);

        progress.Days[2].Status.ShouldBe(DailyGoalStatus.Missed);
        progress.Days[3].Status.ShouldBe(DailyGoalStatus.Completed);
    }

    [Fact]
    public void Calculate_should_complete_day_on_either_goal()
    {
        ChallengeGoal goal = Goal(minutes: 30, kilometers: 3.5f);

        DailyGoalProgress progress = Calculate([Activity(3, 600, meters: 3500)], goal);

        progress.Days[2].Status.ShouldBe(DailyGoalStatus.Completed);
    }

    [Fact]
    public void Calculate_should_complete_day_on_elevation_and_calories()
    {
        DailyGoalProgress elevation = Calculate(
            [Activity(3, 60, elevation: 99.9f), Activity(4, 60, elevation: 100)],
            Goal(minutes: null, elevation: 100));
        DailyGoalProgress calories = Calculate(
            [Activity(3, 60, calories: 100), Activity(3, 60, calories: 100)],
            Goal(minutes: null, calories: 200));

        elevation.Days[2].Status.ShouldBe(DailyGoalStatus.Missed);
        elevation.Days[3].Status.ShouldBe(DailyGoalStatus.Completed);
        calories.Days[2].Status.ShouldBe(DailyGoalStatus.Completed);
    }

    [Fact]
    public void Calculate_should_ignore_other_activity_types()
    {
        DailyGoalProgress progress = Calculate([Activity(3, 3600, ActivityType.Ride)]);

        progress.Days[2].Status.ShouldBe(DailyGoalStatus.Missed);
        progress.Days[2].Activities.ShouldBeEmpty();
    }

    [Fact]
    public void Calculate_should_ignore_distance_for_types_without_distance()
    {
        DailyGoalProgress progress = Calculate(
            [Activity(3, 600, ActivityType.Yoga, meters: 5000)],
            Goal(minutes: null, kilometers: 3.5f));

        progress.Days[2].Status.ShouldBe(DailyGoalStatus.Missed);
        progress.Days[2].Meters.ShouldBe(0);
    }

    [Fact]
    public void Calculate_should_reach_exact_distance_goal()
    {
        List<int> missed = [];

        for (int i = 1; i <= 2000; i++)
        {
            DailyGoalProgress progress = Calculate(
                [Activity(3, 60, meters: i * 100)],
                Goal(minutes: null, kilometers: i / 10f));

            if (progress.Days[2].Status != DailyGoalStatus.Completed) missed.Add(i);
        }

        missed.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Europe/Oslo", "2026-12-23T23:30:00Z", "2026-12-24")]
    [InlineData("Europe/Oslo", "2027-06-30T22:30:00Z", "2027-07-01")]
    [InlineData("America/New_York", "2026-12-24T04:30:00Z", "2026-12-23")]
    public void Calculate_should_use_date_in_time_zone_of_challenge(
        string timeZoneId,
        string start,
        string expectedDate)
    {
        DateOnly date = DateOnly.Parse(expectedDate);
        Challenge challenge = new()
        {
            Measurement = ChallengeMeasurement.DailyGoal,
            TimeZoneId = timeZoneId,
            Start = ChallengePeriod.GetStart(date.AddDays(-1), timeZoneId),
            End = ChallengePeriod.GetEnd(date.AddDays(1), timeZoneId),
        };
        Activity activity = Activity(1, 1800);
        activity.Details.StartDate = DateTimeOffset.Parse(start);

        DailyGoalProgress progress =
            DailyGoalCalculator.Calculate(challenge, Goal(), [activity], s_joinedTevling, date);

        progress.Days.Single(d => d.Status == DailyGoalStatus.Completed).Date.ShouldBe(date);
    }

    [Fact]
    public void Calculate_should_include_first_and_last_day()
    {
        Activity last = Activity(24, 1800);
        last.Details.StartDate = new DateTimeOffset(2026, 12, 24, 20, 0, 0, TimeSpan.Zero);

        DailyGoalProgress progress = Calculate([last], today: new DateOnly(2026, 12, 24));

        progress.Days.Count.ShouldBe(24);
        progress.Days[0].Number.ShouldBe(1);
        progress.Days[0].Date.ShouldBe(new DateOnly(2026, 12, 1));
        progress.Days[^1].Number.ShouldBe(24);
        progress.Days[^1].Date.ShouldBe(new DateOnly(2026, 12, 24));
        progress.Days[^1].Status.ShouldBe(DailyGoalStatus.Completed);
    }

    [Theory]
    [InlineData("Europe/Oslo")]
    [InlineData("America/New_York")]
    [InlineData("Pacific/Auckland")]
    public void Calculate_should_use_dates_chosen_by_creator(string timeZoneId)
    {
        Challenge challenge = Challenge();
        challenge.TimeZoneId = timeZoneId;
        challenge.Start = ChallengePeriod.GetStart(new DateOnly(2026, 12, 1), timeZoneId);
        challenge.End = ChallengePeriod.GetEnd(new DateOnly(2026, 12, 24), timeZoneId);

        DailyGoalProgress progress =
            DailyGoalCalculator.Calculate(challenge, Goal(), [], s_joinedTevling, s_today);

        progress.Days[0].Date.ShouldBe(new DateOnly(2026, 12, 1));
        progress.Days[^1].Date.ShouldBe(new DateOnly(2026, 12, 24));
    }

    [Fact]
    public void Calculate_should_handle_rest_days()
    {
        ChallengeGoal goal = Goal();
        goal.RestDays = [DayOfWeek.Sunday];
        int[] completed = [1, 2, 3, 4, 5, 7, 8, 9, 11, 12, 14];

        DailyGoalProgress progress = Calculate(completed.Select(day => Activity(day, 1800)), goal);

        progress.CompletedDays.ShouldBe(11);
        progress.TrainingDays.ShouldBe(21);
        progress.ElapsedTrainingDays.ShouldBe(12);
        progress.LongestStreak.ShouldBe(8);
    }

    [Fact]
    public void Calculate_should_not_complete_rest_day()
    {
        ChallengeGoal goal = Goal();
        goal.RestDays = [DayOfWeek.Sunday];

        DailyGoalProgress progress = Calculate([Activity(6, 3600)], goal);

        progress.Days[5].Status.ShouldBe(DailyGoalStatus.RestDay);
        progress.Days[5].Activities.ShouldHaveSingleItem();
        progress.CompletedDays.ShouldBe(0);
    }

    [Fact]
    public void Calculate_should_complete_days_before_first_day()
    {
        int[] completed = [8, 9, 10, 11, 12, 13];

        DailyGoalProgress progress = Calculate(
            completed.Select(day => Activity(day, 1800)),
            joinedTevling: new DateOnly(2026, 12, 10));

        progress.Days[7].Status.ShouldBe(DailyGoalStatus.Completed);
        progress.Days[8].Status.ShouldBe(DailyGoalStatus.Completed);
        progress.Days.Take(7).ShouldAllBe(d => d.Status == DailyGoalStatus.BeforeJoining);
        progress.CompletedDays.ShouldBe(6);
        progress.ElapsedTrainingDays.ShouldBe(13);
        progress.ShareText.ShouldBe("46 %");
        progress.TrainingDays.ShouldBe(24);
    }

    [Fact]
    public void Calculate_should_mark_days_as_missed_for_existing_athlete()
    {
        DailyGoalProgress progress = Calculate([]);

        progress.Days[2].Status.ShouldBe(DailyGoalStatus.Missed);
    }

    [Fact]
    public void Calculate_should_have_no_share_before_start()
    {
        DailyGoalProgress progress = Calculate([], today: new DateOnly(2026, 11, 30));

        progress.Share.ShouldBeNull();
        progress.ShareText.ShouldBe("–");
        progress.Days.ShouldAllBe(d => d.Status == DailyGoalStatus.Upcoming);
    }

    [Fact]
    public void Calculate_should_not_count_today_until_completed()
    {
        DailyGoalProgress progress = Calculate([]);

        progress.Days[13].Status.ShouldBe(DailyGoalStatus.Today);
        progress.Days[13].IsToday.ShouldBeTrue();
        progress.ElapsedTrainingDays.ShouldBe(13);
    }

    [Fact]
    public void CompletedEveryDay_should_only_depend_on_activities()
    {
        IEnumerable<Activity> all = Enumerable.Range(1, 24).Select(day => Activity(day, 1800));
        DateOnly lastDay = new(2026, 12, 24);
        DateOnly joinedLate = new(2026, 12, 10);

        Calculate(all, today: lastDay).CompletedEveryDay.ShouldBeTrue();
        Calculate(all, today: lastDay, joinedTevling: joinedLate).CompletedEveryDay.ShouldBeTrue();
        Calculate(all.Skip(1), today: lastDay).CompletedEveryDay.ShouldBeFalse();
    }

    [Fact]
    public void Rank_should_order_by_share_then_streak_then_name()
    {
        DailyGoalStanding Standing(string name, int completed, int elapsed, int streak) => new(
            new Athlete { Name = name },
            new DailyGoalProgress(Goal(), [], completed, 24, elapsed, streak, false));

        IReadOnlyList<DailyGoalStanding> ranked = DailyGoalCalculator.Rank(
            [
                Standing("Berit", 0, 0, 0),
                Standing("Anne", 0, 0, 0),
                Standing("Nils", 2, 3, 2),
                Standing("Per", 666, 1000, 9),
                Standing("Ola", 4, 6, 3),
                Standing("Eva", 4, 6, 3),
                Standing("Kari", 4, 6, 4),
            ]);

        ranked.Select(s => s.Athlete.Name).ShouldBe(["Kari", "Eva", "Ola", "Nils", "Per", "Anne", "Berit"]);
    }

    [Theory]
    [InlineData(ChallengeMeasurement.DailyGoal, "2026-12-24T22:59:00Z", false)]
    [InlineData(ChallengeMeasurement.DailyGoal, "2026-12-24T23:00:00Z", true)]
    [InlineData(ChallengeMeasurement.Distance, "2026-12-24T22:59:00Z", false)]
    [InlineData(ChallengeMeasurement.Distance, "2026-12-24T23:00:00Z", true)]
    public void HasEnded_should_be_midnight_after_last_day(
        ChallengeMeasurement measurement,
        string now,
        bool expected)
    {
        Challenge challenge = Challenge();
        challenge.Measurement = measurement;

        challenge.HasEnded(DateTimeOffset.Parse(now)).ShouldBe(expected);
    }

    [Theory]
    [InlineData("2026-12-24T22:59:00Z", false)] // Last day
    [InlineData("2026-12-24T23:00:00Z", false)] // The day after, from midnight in Norway
    [InlineData("2026-12-25T22:59:00Z", false)]
    [InlineData("2026-12-25T23:00:00Z", true)] // Two days after
    public void IsOutdated_should_keep_a_daily_goal_for_one_day_after_the_last(string now, bool expected)
    {
        Challenge().IsOutdated(DateTimeOffset.Parse(now)).ShouldBe(expected);
    }

    private static Challenge Challenge()
    {
        return new Challenge
        {
            Measurement = ChallengeMeasurement.DailyGoal,
            Start = ChallengePeriod.GetStart(new DateOnly(2026, 12, 1), ChallengePeriod.DefaultTimeZoneId),
            End = ChallengePeriod.GetEnd(new DateOnly(2026, 12, 24), ChallengePeriod.DefaultTimeZoneId),
        };
    }

    private static ChallengeGoal Goal(
        int? minutes = 30,
        float? kilometers = null,
        int? elevation = null,
        int? calories = null)
    {
        return new ChallengeGoal
        {
            ActivityTypes = [ActivityType.Run, ActivityType.Yoga],
            MinutesPerDay = minutes,
            KilometersPerDay = kilometers,
            MetersElevationPerDay = elevation,
            CaloriesPerDay = calories,
        };
    }

    // 1 December 2026 is a Tuesday
    [Fact]
    public void Calculate_should_never_make_the_first_day_a_rest_day()
    {
        ChallengeGoal goal = Goal();
        goal.RestDays = [DayOfWeek.Tuesday];

        DailyGoalProgress progress = Calculate([], goal);

        progress.Days[0].Status.ShouldBe(DailyGoalStatus.Missed);
        progress.Days[7].Status.ShouldBe(DailyGoalStatus.RestDay);
        progress.TrainingDays.ShouldBe(21);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Calculate_should_require_the_first_day_for_the_bonus(bool firstDayCompleted)
    {
        ChallengeGoal goal = Goal();
        goal.RestDays = [DayOfWeek.Tuesday];
        IEnumerable<int> days = Enumerable.Range(1, 24)
            .Where(day => day is not (8 or 15 or 22) && (day > 1 || firstDayCompleted));

        DailyGoalProgress progress = Calculate(
            days.Select(day => Activity(day, 1800)),
            goal,
            new DateOnly(2026, 12, 25));

        progress.CompletedEveryDay.ShouldBe(firstDayCompleted);
    }

    private static Activity Activity(
        int day,
        int seconds,
        ActivityType type = ActivityType.Run,
        float meters = 0,
        float elevation = 0,
        float calories = 0)
    {
        return new Activity
        {
            Details = new ActivityDetails
            {
                StartDate = new DateTimeOffset(2026, 12, day, 11, 0, 0, TimeSpan.Zero),
                Type = type,
                MovingTimeInSeconds = seconds,
                DistanceInMeters = meters,
                TotalElevationGain = elevation,
                Calories = calories,
            },
        };
    }

    private static DailyGoalProgress Calculate(
        IEnumerable<Activity> activities,
        ChallengeGoal? goal = null,
        DateOnly? today = null,
        DateOnly? joinedTevling = null)
    {
        return DailyGoalCalculator.Calculate(
            Challenge(),
            goal ?? Goal(),
            activities,
            joinedTevling ?? s_joinedTevling,
            today ?? s_today);
    }
}
