using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Shouldly;
using Tevling.Components;
using Tevling.Model;
using Tevling.Services;
using Tevling.Strava;
using Tevling.Utils;
using Xunit;

namespace Tevling.Pages;

public class ChallengeDetailsTests : BunitContext
{
    private const int Me = 1;

    private readonly IChallengeService _challengeService = Substitute.For<IChallengeService>();

    public ChallengeDetailsTests()
    {
        IAuthenticationService authenticationService = Substitute.For<IAuthenticationService>();
        authenticationService.GetCurrentAthleteAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new Athlete { Id = Me }));

        Services.AddSingleton(authenticationService);
        Services.AddSingleton(_challengeService);
        Services.AddSingleton<TimeProvider>(
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 14, 11, 0, 0, TimeSpan.Zero)));
        Services.AddSingleton<ActivityTypeTranslator>();
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Participant_should_see_calendar_first_with_today_selected()
    {
        Setup(Challenge(), Me);

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.FindAll(".ButtonGroup button").Count.ShouldBe(2);
        cut.FindAll(".days button.day").Count.ShouldBe(24);
        cut.Find(".day.selected").ClassList.ShouldContain("today");
        cut.FindAll(".leaderboard").ShouldBeEmpty();
    }

    [Fact]
    public void Subtitle_should_separate_type_and_goal()
    {
        Setup(Challenge(), Me);

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        IStringLocalizer<ChallengeDetails> loc = Services.GetRequiredService<IStringLocalizer<ChallengeDetails>>();
        // Whitespace collapses in the browser
        Regex.Replace(cut.Find(".subtitle").TextContent, @"\s+", " ")
            .ShouldContain($"{loc["DailyGoal"]} · {string.Format(loc["PerDay"], "30 min")}");
    }

    [Fact]
    public void Tab_parameter_should_open_leaderboard()
    {
        Setup(Challenge(), Me);
        Services.GetRequiredService<NavigationManager>().NavigateTo("challenges/5?tab=leaderboard");

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.FindAll(".leaderboard").ShouldHaveSingleItem();
        cut.FindAll(".days").ShouldBeEmpty();
    }

    [Fact]
    public void Others_should_only_see_leaderboard()
    {
        Setup(Challenge(), 2);

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.FindAll(".leaderboard").ShouldHaveSingleItem();
        cut.FindAll(".ButtonGroup").ShouldBeEmpty();
        cut.FindAll(".days").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("participant", true)]
    [InlineData("invited", true)]
    [InlineData("creator", true)]
    [InlineData("other", false)]
    public void Private_challenge_should_only_be_visible_to_some(string role, bool visible)
    {
        Challenge challenge = Challenge();
        challenge.IsPrivate = true;
        if (role == "invited") challenge.InvitedAthletes = [new Athlete { Id = Me }];
        if (role == "creator") challenge.CreatedById = Me;
        Setup(challenge, role == "participant" ? Me : 2);

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.Markup.Contains("404 - ").ShouldBe(!visible);
    }

    [Fact]
    public void Unknown_challenge_should_not_be_found()
    {
        RenderPage().Markup.ShouldContain("404 - ");
    }

    [Fact]
    public void Challenge_of_another_type_should_not_be_found()
    {
        Challenge challenge = Challenge();
        challenge.Measurement = ChallengeMeasurement.Distance;
        Setup(challenge, Me);

        RenderPage().Markup.ShouldContain("404 - ");
    }

    [Fact]
    public void Rest_day_should_show_info_and_activities()
    {
        Setup(Challenge(), Me);
        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.FindAll(".days button.day")[5].Click(); // Sunday the 6th

        cut.Find(".day-info").TextContent.ShouldContain(CalendarText("RestDayInfo"));
        cut.Find(".day-info").TextContent.ShouldContain(
            Services.GetRequiredService<ActivityTypeTranslator>().Translate(ActivityType.Run));
    }

    [Fact]
    public void Subtitle_should_show_the_dates_of_the_challenge()
    {
        Challenge challenge = Challenge();
        challenge.Start = challenge.Start.ToUniversalTime();
        challenge.End = challenge.End.ToUniversalTime();
        Setup(challenge, Me);

        RenderPage().Markup.ShouldContain(
            $"{new DateOnly(2026, 12, 1).ToString("d")} - {new DateOnly(2026, 12, 24).ToString("d")}");
    }

    [Theory]
    [InlineData(24, true)]
    [InlineData(25, false)]
    public void Advent_calendar_should_have_a_tree_in_the_title(int lastDay, bool tree)
    {
        Challenge challenge = Challenge();
        challenge.End = new DateTimeOffset(2026, 12, lastDay + 1, 0, 0, 0, TimeSpan.FromHours(1));
        Setup(challenge, Me);

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.Find("h1").TextContent.Contains("🎄").ShouldBe(tree);
    }

    [Fact]
    public void Leave_should_require_confirmation()
    {
        Setup(Challenge(), Me);
        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        // The button only opens the dialog, which Bootstrap handles
        IElement leave = cut.Find("button.leave-challenge");
        leave.GetAttribute("data-bs-target").ShouldBe("#leaveChallenge");
        leave.HasAttribute("blazor:onclick").ShouldBeFalse();
        _challengeService.DidNotReceiveWithAnyArgs().LeaveChallengeAsync(default, default);

        cut.Find("button.confirm-leave").Click();

        _challengeService.Received().LeaveChallengeAsync(Me, 5, Arg.Any<CancellationToken>());
        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/challenges");
    }

    // Nobody can join an ended challenge, so leaving it could not be undone
    [Fact]
    public void Ended_challenge_should_not_offer_to_leave()
    {
        Challenge challenge = Challenge();
        challenge.End = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.FromHours(1));
        Setup(challenge, Me);

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.FindAll(".days").ShouldHaveSingleItem();
        cut.FindAll("button.leave-challenge").ShouldBeEmpty();
        cut.FindAll("button.confirm-leave").ShouldBeEmpty();
    }

    [Fact]
    public void Participant_should_be_able_to_change_activity_types()
    {
        Challenge challenge = Challenge();
        challenge.ActivityTypes = [ActivityType.Run, ActivityType.Ride];
        Setup(challenge, Me);
        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.Find("button.change-types").Click();
        cut.Find("button.activity-type[data-type='Ride']").Click();
        cut.Find("button.save-types").Click();

        _challengeService.Received().UpdateGoalActivityTypesAsync(
            Me,
            5,
            Arg.Is<ICollection<ActivityType>>(
                types => types.SequenceEqual(new[] { ActivityType.Run, ActivityType.Ride })),
            Arg.Any<CancellationToken>());
        cut.FindAll("button.save-types").ShouldBeEmpty();
    }

    [Fact]
    public void Rejected_change_of_activity_types_should_be_reported_until_a_save_succeeds()
    {
        Setup(Challenge(), Me);
        RejectNextSave(Task.FromException(new InvalidOperationException()));
        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        SaveActivityTypes(cut);

        cut.Find(".save-error").TextContent.Trim().ShouldBe(PageText("NotSaved"));
        _challengeService.Received(2).GetDailyGoalStandingsAsync(5, Arg.Any<CancellationToken>());

        SaveActivityTypes(cut);

        cut.FindAll(".save-error").ShouldBeEmpty();
        _challengeService.Received(3).GetDailyGoalStandingsAsync(5, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Rejected_change_should_not_follow_to_another_challenge()
    {
        Setup(Challenge(), Me);
        RejectNextSave(Task.FromException(new InvalidOperationException()));
        IRenderedComponent<ChallengeDetails> cut = RenderPage();
        SaveActivityTypes(cut);
        Challenge other = Challenge();
        other.Id = 6;
        _challengeService.GetChallengeByIdAsync(6, Arg.Any<CancellationToken>()).Returns(other);

        cut.Render(p => p.Add(c => c.Id, 6));

        cut.FindAll(".save-error").ShouldBeEmpty();
    }

    [Fact]
    public async Task Change_rejected_after_leaving_the_page_should_not_be_reported_on_another_challenge()
    {
        Setup(Challenge(), Me);
        TaskCompletionSource save = new();
        RejectNextSave(save.Task);
        IRenderedComponent<ChallengeDetails> cut = RenderPage();
        SaveActivityTypes(cut);
        Challenge other = Challenge();
        other.Id = 6;
        _challengeService.GetChallengeByIdAsync(6, Arg.Any<CancellationToken>()).Returns(other);
        cut.Render(p => p.Add(c => c.Id, 6));

        await cut.InvokeAsync(() => save.SetException(new InvalidOperationException()));

        cut.FindAll(".save-error").ShouldBeEmpty();
    }

    [Fact]
    public void Activity_types_should_not_be_saved_without_any_type()
    {
        Setup(Challenge(), Me);
        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.Find("button.change-types").Click();
        cut.Find("button.activity-type[data-type='Run']").Click();

        cut.Find("button.save-types").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void Ended_challenge_should_not_offer_to_change_activity_types()
    {
        Challenge challenge = Challenge();
        challenge.End = new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.FromHours(1));
        Setup(challenge, Me);

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.FindAll(".counts-types").ShouldHaveSingleItem();
        cut.FindAll("button.change-types").ShouldBeEmpty();
    }

    [Fact]
    public void First_day_should_be_selected_before_start()
    {
        Challenge challenge = Challenge();
        DailyGoalDay[] days =
        [
            new(new DateOnly(2026, 12, 1), 1, DailyGoalStatus.Upcoming, false, 0, 0, 0, 0, []),
            new(new DateOnly(2026, 12, 2), 2, DailyGoalStatus.Upcoming, false, 0, 0, 0, 0, []),
            new(new DateOnly(2026, 12, 3), 3, DailyGoalStatus.RestDay, false, 0, 0, 0, 0, []),
        ];
        Setup(challenge, Me);
        _challengeService.GetDailyGoalStandingsAsync(5, Arg.Any<CancellationToken>()).Returns(
        [
            new DailyGoalStanding(
                new Athlete { Id = Me },
                new DailyGoalProgress(new ChallengeGoal { MinutesPerDay = 30 }, days, 0, 1, 0, 0, false)),
        ]);

        IRenderedComponent<ChallengeDetails> cut = RenderPage();

        cut.Find(".day.selected .number").TextContent.ShouldBe("1");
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
            CreatedById = 99,
        };
    }

    // The athlete with the given ID participates, resting on Sundays
    private void Setup(Challenge challenge, int participantId)
    {
        Athlete participant = new() { Id = participantId, Name = "Kari" };
        challenge.Athletes = [participant];

        ChallengeGoal goal = new()
        {
            AthleteId = participantId,
            ActivityTypes = [ActivityType.Run],
            RestDays = [DayOfWeek.Sunday],
            MinutesPerDay = 30,
        };
        Activity onRestDay = new()
        {
            Details = new ActivityDetails
            {
                StartDate = new DateTimeOffset(2026, 12, 6, 11, 0, 0, TimeSpan.Zero),
                Type = ActivityType.Run,
                MovingTimeInSeconds = 1800,
            },
        };
        DailyGoalProgress progress = DailyGoalCalculator.Calculate(
            challenge, goal, [onRestDay], new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 14));

        _challengeService.GetChallengeByIdAsync(5, Arg.Any<CancellationToken>()).Returns(challenge);
        _challengeService.GetDailyGoalStandingsAsync(5, Arg.Any<CancellationToken>())
            .Returns([new DailyGoalStanding(participant, progress)]);
    }

    private IRenderedComponent<ChallengeDetails> RenderPage()
    {
        return Render<ChallengeDetails>(p => p.Add(c => c.Id, 5));
    }

    // Only the first save gets the given result, later saves succeed
    private void RejectNextSave(Task result)
    {
        _challengeService
            .UpdateGoalActivityTypesAsync(
                Me,
                5,
                Arg.Any<ICollection<ActivityType>>(),
                Arg.Any<CancellationToken>())
            .Returns(result, Task.CompletedTask);
    }

    private static void SaveActivityTypes(IRenderedComponent<ChallengeDetails> cut)
    {
        cut.Find("button.change-types").Click();
        cut.Find("button.save-types").Click();
    }

    private string PageText(string key)
    {
        return Services.GetRequiredService<IStringLocalizer<ChallengeDetails>>()[key];
    }

    private string CalendarText(string key)
    {
        return Services.GetRequiredService<IStringLocalizer<DailyGoalCalendar>>()[key];
    }
}
