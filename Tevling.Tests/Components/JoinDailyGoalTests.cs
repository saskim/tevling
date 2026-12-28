using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Tevling.Model;
using Tevling.Services;
using Tevling.Strava;
using Xunit;

namespace Tevling.Components;

public class JoinDailyGoalTests : BunitContext
{
    private const string Level = "input[name=goal-level]";
    private const string Unit = "input[name=goal-unit]";
    private const string RestDay = "input[name=rest-day]";

    private readonly IChallengeService _challengeService = Substitute.For<IChallengeService>();
    private ChallengeGoalFormModel? _goal;

    public JoinDailyGoalTests()
    {
        _challengeService.GetRecentActivitiesAsync(1, "Europe/Oslo", Arg.Any<CancellationToken>()).Returns([]);
        Services.AddSingleton(_challengeService);
        Services.AddSingleton<TimeProvider>(
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 14, 11, 0, 0, TimeSpan.Zero)));
        Services.AddSingleton<ActivityTypeTranslator>();
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Should_not_give_a_goal_before_types_are_chosen()
    {
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(Challenge());

        _goal.ShouldBeNull();
        cut.FindAll(RestDay).ShouldBeEmpty();
        cut.FindAll(Level).ShouldBeEmpty();
    }

    [Fact]
    public void Should_suggest_slight_increase()
    {
        Trained(ActivityType.Yoga, 18);
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(Challenge());

        Select(cut, ActivityType.Yoga);

        cut.Find($"{Level}[value=SlightIncrease]").HasAttribute("checked").ShouldBeTrue();
        _goal!.MinutesPerDay.ShouldBe(20);

        cut.Find($"{Level}[value=MoreIncrease]").Change("MoreIncrease");

        _goal!.MinutesPerDay.ShouldBe(25);
    }

    [Fact]
    public void Should_suggest_easy_start_without_activities()
    {
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(Challenge());

        Select(cut, ActivityType.Yoga);

        cut.Find($"{Level}[value=SameLevel]").HasAttribute("checked").ShouldBeTrue();
        cut.Markup.ShouldContain(Text("EasyStart"));
        cut.FindAll("a[href=profile]").ShouldHaveSingleItem();

        cut.Find($"{Level}[value=Own]").Change("Own");

        cut.FindAll(".own-percent").ShouldBeEmpty();
        _goal.ShouldBeNull();

        cut.Find(".own-value").Change("12");

        _goal!.MinutesPerDay.ShouldBe(12);
    }

    [Fact]
    public void Should_disable_other_days_after_three_rest_days()
    {
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(Challenge());
        Select(cut, ActivityType.Run);

        foreach (DayOfWeek day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday })
            cut.Find($"{RestDay}[value={day}]").Change(true);

        cut.FindAll(RestDay).Where(e => e.HasAttribute("disabled")).Select(e => e.GetAttribute("value"))
            .ShouldBe(["Thursday", "Friday", "Saturday", "Sunday"]);
        _goal!.RestDays.Count.ShouldBe(3);
    }

    // Today is Monday 14 December 2026
    [Theory]
    [InlineData(14, DayOfWeek.Monday, true)]
    [InlineData(15, DayOfWeek.Tuesday, true)]
    [InlineData(14, DayOfWeek.Tuesday, false)]
    [InlineData(7, DayOfWeek.Monday, false)]
    public void Should_tell_that_the_first_day_is_a_training_day(int startDay, DayOfWeek restDay, bool shown)
    {
        Challenge challenge = Challenge();
        challenge.Start = new DateTimeOffset(2026, 12, startDay, 0, 0, 0, TimeSpan.FromHours(1));
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(challenge);
        Select(cut, ActivityType.Run);

        cut.Find($"{RestDay}[value={restDay}]").Change(true);

        cut.FindAll(".first-day-info").Count.ShouldBe(shown ? 1 : 0);
    }

    [Fact]
    public void Should_hide_unit_choice_when_only_one_is_allowed()
    {
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(Challenge());

        Select(cut, ActivityType.Run);

        cut.FindAll(Unit).ShouldBeEmpty();
    }

    [Fact]
    public void Should_only_offer_units_that_fit_the_types()
    {
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(AllUnitsChallenge());

        Select(cut, ActivityType.Yoga);
        cut.FindAll(Unit).Count.ShouldBe(2);

        Select(cut, ActivityType.Run);
        cut.FindAll(Unit).Count.ShouldBe(4);
        cut.Find($"{Unit}[value=Distance]").Change(true);
        cut.Find($"{Unit}[value=Elevation]").Change(true);
        _goal!.KilometersPerDay.ShouldNotBeNull();
        _goal!.MetersElevationPerDay.ShouldNotBeNull();

        cut.Find($"button[data-type={ActivityType.Run}]").Click();

        _goal!.KilometersPerDay.ShouldBeNull();
        _goal!.MetersElevationPerDay.ShouldBeNull();
        _goal!.MinutesPerDay.ShouldNotBeNull();
    }

    [Fact]
    public void Should_show_both_goals_in_every_suggestion()
    {
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(AllUnitsChallenge());
        Select(cut, ActivityType.Run);

        cut.Find($"{Unit}[value=Distance]").Change(true);

        _goal!.MinutesPerDay.ShouldBe(15);
        _goal!.KilometersPerDay.ShouldBe(1);
        IReadOnlyList<AngleSharp.Dom.IElement> options = cut.FindAll(".goal-option .goal-value");
        options.Count.ShouldBe(3);
        options.ShouldAllBe(o => o.TextContent.Contains("min") && o.TextContent.Contains("km"));
    }

    [Fact]
    public void Should_link_percent_and_value_for_own_goal()
    {
        Trained(ActivityType.Run, 43);
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(Challenge());
        Select(cut, ActivityType.Run);

        cut.Find($"{Level}[value=Own]").Change("Own");

        cut.Find(".own-percent").GetAttribute("value").ShouldBe("10");
        cut.Find(".own-value").GetAttribute("value").ShouldBe("47");
        _goal!.MinutesPerDay.ShouldBe(47);

        cut.Find(".own-percent").Change("15");

        cut.Find(".own-value").GetAttribute("value").ShouldBe("49");
        _goal!.MinutesPerDay.ShouldBe(49);

        cut.Find(".own-value").Change("47");

        cut.Find(".own-percent").GetAttribute("value").ShouldBe("9");
        _goal!.MinutesPerDay.ShouldBe(47);
    }

    [Fact]
    public void Should_only_show_restricted_types_without_search()
    {
        Challenge challenge = Challenge();
        challenge.ActivityTypes = [ActivityType.Run, ActivityType.Walk];

        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(challenge);

        cut.FindAll(".dropdown").ShouldBeEmpty();
        cut.FindAll("button[data-type]").Select(e => e.GetAttribute("data-type")).ShouldBe(["Run", "Walk"]);
    }

    [Fact]
    public void Should_show_and_give_stored_goal_without_fields()
    {
        _challengeService.GetGoalAsync(1, 5, Arg.Any<CancellationToken>()).Returns(
            new ChallengeGoal
            {
                ActivityTypes = [ActivityType.Run],
                RestDays = [DayOfWeek.Sunday],
                MinutesPerDay = 30,
            });

        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(Challenge());

        cut.FindAll("input").ShouldBeEmpty();
        cut.Markup.ShouldContain("30 min");
        cut.Markup.ShouldContain(Text("JoinAgainInfo"));
        _goal!.MinutesPerDay.ShouldBe(30);
        _goal!.ActivityTypes.ShouldBe([ActivityType.Run]);
        _goal!.RestDays.ShouldBe([DayOfWeek.Sunday]);
    }

    [Fact]
    public void Lock_info_and_info_about_earlier_days_should_be_separate_sentences()
    {
        IRenderedComponent<JoinDailyGoal> cut = RenderDialog(Challenge());

        // Whitespace collapses in the browser
        Regex.Replace(cut.Find(".lock-info").TextContent.Trim(), @"\s+", " ")
            .ShouldBe($"{Text("Locked")} {Text("EarlierDays")}");
    }

    private static Challenge Challenge()
    {
        return new Challenge
        {
            Id = 5,
            Title = "Daily",
            Start = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(1)),
            End = new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.FromHours(1)),
            Measurement = ChallengeMeasurement.DailyGoal,
            GoalMeasurements = [ChallengeMeasurement.Time],
            CreatedBy = new Athlete { Name = "Ola" },
        };
    }

    private static Challenge AllUnitsChallenge()
    {
        Challenge challenge = Challenge();
        challenge.GoalMeasurements =
        [
            ChallengeMeasurement.Time, ChallengeMeasurement.Distance, ChallengeMeasurement.Elevation,
            ChallengeMeasurement.Calories,
        ];
        return challenge;
    }

    private IRenderedComponent<JoinDailyGoal> RenderDialog(Challenge challenge)
    {
        return Render<JoinDailyGoal>(
            p => p
                .Add(d => d.Challenge, challenge)
                .Add(d => d.AthleteId, 1)
                .Add(d => d.GoalChanged, (ChallengeGoalFormModel? goal) => _goal = goal));
    }

    // 30 days of the given average, returned as one activity
    private void Trained(ActivityType type, int minutesPerDay)
    {
        _challengeService.GetRecentActivitiesAsync(1, "Europe/Oslo", Arg.Any<CancellationToken>()).Returns(
            [
                new Activity
                {
                    Details = new ActivityDetails { Type = type, MovingTimeInSeconds = minutesPerDay * 30 * 60 },
                },
            ]);
    }

    private void Select(IRenderedComponent<JoinDailyGoal> cut, ActivityType type)
    {
        string name = Services.GetRequiredService<ActivityTypeTranslator>().Translate(type);
        var quick = cut.FindAll($"button.quick-type[data-type={type}]");

        if (quick.Count > 0) quick[0].Click();
        else cut.FindAll(".dropdown-item").Single(e => e.TextContent.Trim() == name).Click();
    }

    private string Text(string key)
    {
        return Services.GetRequiredService<IStringLocalizer<JoinDailyGoal>>()[key];
    }
}
