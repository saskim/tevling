using System;
using System.Linq;
using System.Reactive.Subjects;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FeatureManagement;
using NSubstitute;
using Shouldly;
using Tevling.Components;
using Tevling.Model;
using Tevling.Services;
using Tevling.Strava;
using Xunit;

namespace Tevling.Pages;

public class ChallengesTests : BunitContext
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 14, 11, 0, 0, TimeSpan.Zero);

    private readonly Subject<FeedUpdate<Challenge>> _feed = new();

    public ChallengesTests()
    {
        IAuthenticationService authenticationService = Substitute.For<IAuthenticationService>();
        authenticationService.GetCurrentAthleteAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new Athlete { Id = 1 }));
        IChallengeService challengeService = Substitute.For<IChallengeService>();
        challengeService.GetChallengesAsync(1, Arg.Any<ChallengeFilter>(), Arg.Any<Paging?>(), Arg.Any<CancellationToken>())
            .Returns([Challenge(5, 1)]);
        challengeService.GetChallengeFeed(1).Returns(_feed);
        IBrowserTime browserTime = Substitute.For<IBrowserTime>();
        browserTime.ConvertToLocal(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(s_now));
        IFeatureManager featureManager = Substitute.For<IFeatureManager>();
        featureManager.IsEnabledAsync(Arg.Any<string>()).Returns(true);

        Services.AddSingleton(authenticationService);
        Services.AddSingleton(challengeService);
        Services.AddSingleton(browserTime);
        Services.AddSingleton(featureManager);
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        Services.AddSingleton<TimeProvider>(new FixedTimeProvider(s_now));
        Services.AddSingleton<ActivityTypeTranslator>();
        Services.AddLocalization();
        Services.AddLogging();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // An open join dialog must not move to another challenge when the list changes
    [Fact]
    public void Card_should_stay_with_its_challenge_when_a_new_challenge_is_added_above()
    {
        IRenderedComponent<Challenges> cut = Render<Challenges>();
        ChallengeCard card = cut.FindComponent<ChallengeCard>().Instance;

        cut.InvokeAsync(
            () => _feed.OnNext(new FeedUpdate<Challenge> { Item = Challenge(6, 2), Action = FeedAction.Create }));

        cut.WaitForAssertion(() => cut.FindComponents<ChallengeCard>().Count.ShouldBe(2));
        card.Challenge!.Id.ShouldBe(5);
    }

    [Fact]
    public void Challenge_received_twice_should_give_one_card()
    {
        IRenderedComponent<Challenges> cut = Render<Challenges>();

        cut.InvokeAsync(
            () => _feed.OnNext(new FeedUpdate<Challenge> { Item = Challenge(5, 1), Action = FeedAction.Create }));

        cut.FindComponents<ChallengeCard>().ShouldHaveSingleItem();
    }

    private static Challenge Challenge(int id, int startDay)
    {
        return new Challenge
        {
            Id = id,
            Title = $"Challenge {id}",
            Start = new DateTimeOffset(2026, 12, startDay, 0, 0, 0, TimeSpan.FromHours(1)),
            End = new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.FromHours(1)),
            Measurement = ChallengeMeasurement.DailyGoal,
            GoalMeasurements = [ChallengeMeasurement.Time],
            Athletes = [],
        };
    }
}
