using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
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
