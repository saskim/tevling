using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Tevling.Model;
using Tevling.Strava;
using Xunit;

namespace Tevling.Utils;

public class GoalSuggesterTests
{
    private const ChallengeMeasurement Time = ChallengeMeasurement.Time;
    private const ChallengeMeasurement Distance = ChallengeMeasurement.Distance;
    private const ChallengeMeasurement Elevation = ChallengeMeasurement.Elevation;
    private const ChallengeMeasurement Calories = ChallengeMeasurement.Calories;

    // Average per day is given; the activities hold 30 days worth of it
    [Theory]
    [InlineData(Time, 50, 21, "50 / 55 / 60")]
    [InlineData(Time, 15, 21, "15 / 20 / -")]
    [InlineData(Time, 18, 21, "- / 20 / 25")]
    [InlineData(Time, 18, 12, "- / 35 / 40")]
    [InlineData(Time, 14, 21, "15 / 20 / 25")]
    [InlineData(Time, 14, 12, "15 / 20 / 25")]
    [InlineData(Distance, 0.9, 21, "1 / 2 / 3")]
    [InlineData(Elevation, 100, 21, "100 / 110 / 120")]
    [InlineData(Elevation, 19, 21, "20 / 40 / 60")]
    [InlineData(Calories, 250, 21, "250 / 280 / 300")]
    [InlineData(Calories, 99, 21, "100 / 150 / 200")]
    public void Suggest_should_round_up_suggestions(
        ChallengeMeasurement measurement,
        double average,
        int trainingDays,
        string expected)
    {
        GoalSuggestions suggestions = GoalSuggester.Suggest(
            [Activity(measurement, average * 30)],
            [ActivityType.Run],
            [measurement],
            days: 21,
            trainingDays);

        string actual = string.Join(
            " / ",
            new[]
            {
                GoalSuggestionLevel.SameLevel, GoalSuggestionLevel.SlightIncrease, GoalSuggestionLevel.MoreIncrease,
            }.Select(level => suggestions.Options.SingleOrDefault(o => o.Level == level)?.Goals[measurement]
                .ToString() ?? "-"));
        actual.ShouldBe(expected);
    }

    [Theory]
    [InlineData(50, false, GoalSuggestionLevel.SlightIncrease)]
    [InlineData(14, true, GoalSuggestionLevel.SameLevel)]
    public void Suggest_should_choose_default_from_amount_of_data(
        double average,
        bool littleData,
        GoalSuggestionLevel expected)
    {
        GoalSuggestions suggestions = GoalSuggester.Suggest(
            [Activity(Time, average * 30)], [ActivityType.Run], [Time], 21, 21);

        suggestions.HasActivities.ShouldBeTrue();
        suggestions.LittleData.ShouldBe(littleData);
        suggestions.Default.ShouldBe(expected);
    }

    [Fact]
    public void Suggest_should_only_merge_levels_when_all_units_are_equal()
    {
        Activity activity = Activity(Time, 18 * 30);
        activity.Details.DistanceInMeters = 2 * 30 * 1000;

        GoalSuggestions suggestions = GoalSuggester.Suggest(
            [activity], [ActivityType.Run], [Time, Distance], 21, 21);

        suggestions.Options.Select(o => (o.Goals[Time], o.Goals[Distance]))
            .ShouldBe([(20, 2), (20, 2.5), (25, 2.5)]);
    }

    [Fact]
    public void Suggest_should_suggest_easy_start_without_activities()
    {
        GoalSuggestions suggestions = GoalSuggester.Suggest(
            [Activity(Time, 1500)], [ActivityType.Yoga], [Time], 21, 21);

        suggestions.HasActivities.ShouldBeFalse();
        suggestions.LittleData.ShouldBeTrue();
        suggestions.Averages[Time].ShouldBe(0);
        suggestions.Options.Select(o => o.Goals[Time]).ShouldBe([15, 20, 25]);
    }

    [Fact]
    public void Suggest_should_adjust_average_for_rest_days()
    {
        GoalSuggestions suggestions = GoalSuggester.Suggest(
            [Activity(Time, 18 * 30)], [ActivityType.Run], [Time], 21, 12);

        suggestions.Averages[Time].ShouldBe(31.5, 0.001);
    }

    [Theory]
    [InlineData(Time, 43, 15, 49)]
    [InlineData(Distance, 4.2, 10, 4.6)]
    [InlineData(Time, 50, -20, 40)]
    [InlineData(Time, 10, -99, 1)]
    [InlineData(Distance, 1, -99, 0.1)]
    [InlineData(Elevation, 10, -100, 1)]
    [InlineData(Calories, 10, -100, 1)]
    public void FromPercent_should_round_to_nearest_step(
        ChallengeMeasurement measurement,
        double average,
        double percent,
        double expected)
    {
        GoalSuggester.FromPercent(measurement, average, percent).ShouldBe(expected, 0.0001);
    }

    [Fact]
    public void ToPercent_should_round_to_whole_percent()
    {
        GoalSuggester.ToPercent(50, 47).ShouldBe(-6);
        GoalSuggester.ToPercent(0, 30).ShouldBeNull();
    }

    private static Activity Activity(ChallengeMeasurement measurement, double sum)
    {
        ActivityDetails details = new() { Type = ActivityType.Run };
        switch (measurement)
        {
            case ChallengeMeasurement.Time:
                details.MovingTimeInSeconds = (int)(sum * 60);
                break;
            case ChallengeMeasurement.Distance:
                details.DistanceInMeters = (float)(sum * 1000);
                break;
            case ChallengeMeasurement.Elevation:
                details.TotalElevationGain = (float)sum;
                break;
            case ChallengeMeasurement.Calories:
                details.Calories = (float)sum;
                break;
        }

        return new Activity { Details = details };
    }
}
