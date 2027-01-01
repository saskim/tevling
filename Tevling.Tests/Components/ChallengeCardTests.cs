using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.FeatureManagement;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Tevling.Model;
using Tevling.Services;
using Tevling.Strava;
using Xunit;

namespace Tevling.Components;

public class ChallengeCardTests : BunitContext
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 14, 11, 0, 0, TimeSpan.Zero);

    private readonly IChallengeService _challengeService = Substitute.For<IChallengeService>();

    public ChallengeCardTests()
    {
        IBrowserTime browserTime = Substitute.For<IBrowserTime>();
        browserTime.ConvertToLocal(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(s_now));
        _challengeService.GetRecentActivitiesAsync(1, "Europe/Oslo", Arg.Any<CancellationToken>()).Returns([]);

        Services.AddSingleton(_challengeService);
        Services.AddSingleton(browserTime);
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        Services.AddSingleton<TimeProvider>(new FixedTimeProvider(s_now));
        IFeatureManager featureManager = Substitute.For<IFeatureManager>();
        featureManager.IsEnabledAsync(Arg.Any<string>()).Returns(true);
        Services.AddSingleton(featureManager);
        Services.AddSingleton<ActivityTypeTranslator>();
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Join_should_open_dialog_without_joining()
    {
        Challenge challenge = Challenge();
        IRenderedComponent<ChallengeCard> cut = RenderCard(challenge);

        cut.Find(".challenge-card button.join-challenge").Click();

        cut.FindComponents<JoinDailyGoal>().ShouldHaveSingleItem();
        cut.Find("#joinChallenge-5 button.confirm-join").HasAttribute("disabled").ShouldBeTrue();
        _challengeService.DidNotReceiveWithAnyArgs().JoinChallengeAsync(default, default);
    }

    [Fact]
    public void Join_dialog_should_offer_to_join_again_with_stored_goal()
    {
        StoreGoal();
        IRenderedComponent<ChallengeCard> cut = RenderCard(Challenge());

        cut.Find(".challenge-card button.join-challenge").Click();

        var button = cut.Find("#joinChallenge-5 button.confirm-join");
        button.HasAttribute("disabled").ShouldBeFalse();
        button.TextContent.Trim().ShouldBe(Text("JoinAgain"));
    }

    [Fact]
    public void Failed_join_should_be_shown_on_the_card()
    {
        StoreGoal();
        _challengeService.JoinChallengeAsync(1, 5, Arg.Any<ChallengeGoalFormModel?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());
        IRenderedComponent<ChallengeCard> cut = RenderCard(Challenge());
        cut.Find(".challenge-card button.join-challenge").Click();

        cut.Find("#joinChallenge-5 button.confirm-join").Click();

        cut.Find(".challenge-card .join-failed").TextContent.Trim().ShouldBe(Text("JoinFailed"));
    }

    [Fact]
    public void Join_dialog_should_stay_after_joining()
    {
        StoreGoal();
        Challenge joined = Challenge();
        joined.Athletes = [new Athlete { Id = 1 }];
        _challengeService.JoinChallengeAsync(1, 5, Arg.Any<ChallengeGoalFormModel?>(), Arg.Any<CancellationToken>())
            .Returns(joined);
        _challengeService.GetDailyGoalStandingsAsync(5, Arg.Any<CancellationToken>()).Returns([]);
        IRenderedComponent<ChallengeCard> cut = RenderCard(Challenge());
        cut.Find(".challenge-card button.join-challenge").Click();

        cut.Find("#joinChallenge-5 button.confirm-join").Click();

        cut.FindAll("#joinChallenge-5").ShouldHaveSingleItem();
        cut.FindAll(".challenge-card button.join-challenge").ShouldBeEmpty();
    }

    [Fact]
    public void Join_should_join_existing_types_directly()
    {
        Challenge challenge = Challenge();
        challenge.Measurement = ChallengeMeasurement.Distance;
        _challengeService.JoinChallengeAsync(1, 5, Arg.Any<ChallengeGoalFormModel?>(), Arg.Any<CancellationToken>())
            .Returns(challenge);
        IRenderedComponent<ChallengeCard> cut = RenderCard(challenge);

        cut.Find(".challenge-card button.join-challenge").Click();

        _challengeService.Received().JoinChallengeAsync(1, 5, null, Arg.Any<CancellationToken>());
        cut.FindAll("#joinChallenge-5").ShouldBeEmpty();
    }

    [Fact]
    public void Joined_card_should_show_own_progress()
    {
        Standings(Day(DailyGoalStatus.Completed, 1800, 0), placement: 4, athletes: 7, completed: 10, training: 21);

        IRenderedComponent<ChallengeCard> cut = RenderCard(JoinedChallenge());

        DailyGoalSummary summary = cut.FindComponent<DailyGoalSummary>().Instance;
        summary.AthleteId.ShouldBe(1);
        cut.Markup.ShouldContain($"7 {SummaryText("Participants")}");
        // Own numbers are shown on the back of the card
        cut.FindAll("span")
            .ShouldNotContain(s => s.TextContent.Trim() == string.Format(SummaryText("DaysCompleted"), 10, 21));
        cut.Markup.ShouldContain($"{SummaryText("GoalReached")} 🎉");
        cut.Find(".day-stripe").GetAttribute("aria-label")
            .ShouldBe(string.Format(SummaryText("DaysCompleted"), 10, 21));
    }

    [Fact]
    public void Joined_card_should_show_start_date_before_start()
    {
        Standings(Day(DailyGoalStatus.Upcoming, 0, 0, isToday: false));

        IRenderedComponent<ChallengeCard> cut = RenderCard(JoinedChallenge());

        string date = new DateOnly(2026, 12, 1).ToString(SummaryText("ShortDateFormat"));
        cut.Markup.ShouldContain(string.Format(SummaryText("StartsOn"), date));
    }

    [Fact]
    public void Joined_card_should_show_the_dates_and_time_zone_of_the_challenge()
    {
        Standings(Day(DailyGoalStatus.Today, 0, 0));
        Challenge challenge = JoinedChallenge();
        challenge.Start = challenge.Start.ToUniversalTime();
        challenge.End = challenge.End.ToUniversalTime();

        IRenderedComponent<ChallengeCard> cut = RenderCard(challenge);

        string properties = cut.Find(".challenge-properties").TextContent;
        properties.ShouldContain(
            $"{new DateOnly(2026, 12, 1).ToString("d")} - {new DateOnly(2026, 12, 24).ToString("d")}");
        properties.ShouldContain("(Europe/Oslo)");
    }

    [Fact]
    public void Joined_card_should_show_the_unit_closest_to_being_reached()
    {
        Standings(Day(DailyGoalStatus.Today, 600, 3000));

        IRenderedComponent<ChallengeCard> cut = RenderCard(JoinedChallenge());

        cut.Markup.ShouldContain(string.Format(SummaryText("TodayProgress"), 3, 3.5.ToString("0.#"), "km"));
    }

    [Fact]
    public void Joined_card_should_link_to_the_calendar()
    {
        Standings(Day(DailyGoalStatus.Today, 0, 0));

        IRenderedComponent<ChallengeCard> cut = RenderCard(JoinedChallenge());

        cut.FindAll("a[href='challenges/5']").ShouldHaveSingleItem().TextContent.Trim()
            .ShouldBe(SummaryText("OpenCalendar"));
    }

    [Fact]
    public void Scoreboard_should_link_to_the_full_leaderboard()
    {
        _challengeService.GetScoreBoardAsync(5, Arg.Any<CancellationToken>()).Returns(new ScoreBoard([]));
        IRenderedComponent<ChallengeCard> cut = RenderCard(Challenge());

        cut.Find(".challenge-card").Click();

        cut.FindAll("a[href='challenges/5?tab=leaderboard']").ShouldHaveSingleItem().TextContent.Trim()
            .ShouldBe(Text("FullLeaderboard"));
    }

    [Fact]
    public void Scoreboard_should_show_own_completed_days()
    {
        Standings(Day(DailyGoalStatus.Today, 0, 0), completed: 10, training: 21);
        _challengeService.GetScoreBoardAsync(5, Arg.Any<CancellationToken>()).Returns(new ScoreBoard([]));
        IRenderedComponent<ChallengeCard> cut = RenderCard(JoinedChallenge());

        cut.Find(".challenge-card").Click();

        cut.Find(".own-days").TextContent.Trim().ShouldBe(string.Format(Text("YourDays"), 10, 21));
    }

    [Fact]
    public void Scoreboard_should_not_show_own_days_to_others()
    {
        _challengeService.GetScoreBoardAsync(5, Arg.Any<CancellationToken>()).Returns(new ScoreBoard([]));
        IRenderedComponent<ChallengeCard> cut = RenderCard(Challenge());

        cut.Find(".challenge-card").Click();

        cut.FindAll(".own-days").ShouldBeEmpty();
    }

    [Fact]
    public void Scoreboard_should_calculate_daily_goal_standings_once()
    {
        Standings(Day(DailyGoalStatus.Today, 0, 0), completed: 10, training: 21);
        IRenderedComponent<ChallengeCard> cut = RenderCard(JoinedChallenge());
        _challengeService.ClearReceivedCalls();

        cut.Find(".challenge-card").Click();

        _challengeService.Received(1).GetDailyGoalStandingsAsync(5, Arg.Any<CancellationToken>());
        _challengeService.DidNotReceive().GetScoreBoardAsync(5, Arg.Any<CancellationToken>());
        cut.Find(".scoreboard-list .score").TextContent.ShouldBe("77 %");
        cut.Find(".own-days").TextContent.Trim().ShouldBe(string.Format(Text("YourDays"), 10, 21));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Join_failure_should_be_forgotten_when_the_athlete_has_joined(bool successArrivesFirst)
    {
        StoreGoal();
        Challenge joined = Challenge();
        joined.Athletes = [new Athlete { Id = 1 }];
        TaskCompletionSource<Challenge> first = new();
        TaskCompletionSource<Challenge> second = new();
        _challengeService.JoinChallengeAsync(1, 5, Arg.Any<ChallengeGoalFormModel?>(), Arg.Any<CancellationToken>())
            .Returns(first.Task, second.Task);
        _challengeService.GetDailyGoalStandingsAsync(5, Arg.Any<CancellationToken>()).Returns([]);
        IRenderedComponent<ChallengeCard> cut = RenderCard(Challenge());
        cut.Find(".challenge-card button.join-challenge").Click();
        cut.Find("#joinChallenge-5 button.confirm-join").Click();
        cut.Find("#joinChallenge-5 button.confirm-join").Click();
        Action succeed = () => first.SetResult(joined);
        Action fail = () => second.SetException(new InvalidOperationException());

        await cut.InvokeAsync(successArrivesFirst ? succeed : fail);
        await cut.InvokeAsync(successArrivesFirst ? fail : succeed);
        cut.WaitForAssertion(() => cut.FindAll(".challenge-card button.join-challenge").ShouldBeEmpty());

        // Left from another tab
        cut.Render(p => p.Add(c => c.Challenge, Challenge()));

        cut.FindAll(".join-failed").ShouldBeEmpty();
    }

    private static Challenge JoinedChallenge()
    {
        Challenge challenge = Challenge();
        challenge.Athletes = [new Athlete { Id = 1 }];
        return challenge;
    }

    private static DailyGoalDay Day(DailyGoalStatus status, int seconds, float meters, bool isToday = true)
    {
        return new DailyGoalDay(new DateOnly(2026, 12, 14), 14, status, isToday, seconds, meters, 0, 0, []);
    }

    // Stands for athlete 1 at the given placement
    private void Standings(
        DailyGoalDay day,
        int placement = 1,
        int athletes = 1,
        int completed = 0,
        int training = 24)
    {
        ChallengeGoal goal = new() { MinutesPerDay = 30, KilometersPerDay = 3.5f };
        IReadOnlyList<DailyGoalStanding> standings =
        [
            .. Enumerable.Range(1, athletes).Select(
                i => new DailyGoalStanding(
                    new Athlete { Id = i == placement ? 1 : 100 + i },
                    new DailyGoalProgress(goal, [day], completed, training, 13, 0, false))),
        ];

        _challengeService.GetDailyGoalStandingsAsync(5, Arg.Any<CancellationToken>()).Returns(standings);
    }

    private string SummaryText(string key)
    {
        return Services.GetRequiredService<IStringLocalizer<DailyGoalSummary>>()[key];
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
            Athletes = [],
        };
    }

    private void StoreGoal()
    {
        _challengeService.GetGoalAsync(1, 5, Arg.Any<CancellationToken>()).Returns(
            new ChallengeGoal { ActivityTypes = [ActivityType.Run], MinutesPerDay = 30 });
    }

    private IRenderedComponent<ChallengeCard> RenderCard(Challenge challenge)
    {
        return Render<ChallengeCard>(p => p.Add(c => c.Challenge, challenge).Add(c => c.AthleteId, 1));
    }

    private string Text(string key)
    {
        return Services.GetRequiredService<IStringLocalizer<ChallengeCard>>()[key];
    }
}
