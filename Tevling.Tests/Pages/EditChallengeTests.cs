using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.FeatureManagement;
using NSubstitute;
using Shouldly;
using Tevling.Components;
using Tevling.Model;
using Tevling.Services;
using Tevling.Utils;
using Xunit;

namespace Tevling.Pages;

public class EditChallengeTests : BunitContext
{
    private static readonly DateOnly s_start = new(2026, 12, 1);

    private readonly IChallengeService _challengeService = Substitute.For<IChallengeService>();

    public EditChallengeTests()
    {
        IAuthenticationService authenticationService = Substitute.For<IAuthenticationService>();
        authenticationService.GetCurrentAthleteAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new Athlete { Id = 1 }));
        _challengeService.GetChallengeTemplatesAsync(1, Arg.Any<CancellationToken>()).Returns([]);
        _challengeService.GetChallengeGroupsAsync(1, Arg.Any<CancellationToken>()).Returns([]);
        IFeatureManager featureManager = Substitute.For<IFeatureManager>();
        featureManager.IsEnabledAsync(Arg.Any<string>()).Returns(true);

        Services.AddSingleton(authenticationService);
        Services.AddSingleton(Substitute.For<IAthleteService>());
        Services.AddSingleton(Substitute.For<IBrowserTime>());
        Services.AddSingleton(_challengeService);
        Services.AddSingleton(featureManager);
        Services.AddSingleton<ActivityTypeTranslator>();
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Rejected_edit_should_keep_the_text_and_restore_the_locked_fields()
    {
        // Nobody has joined when the page is opened, but someone has when it is saved
        _challengeService.GetChallengeByIdAsync(5, Arg.Any<CancellationToken>())
            .Returns(Challenge(), Challenge(new Athlete { Id = 2 }));
        List<ChallengeFormModel> saved = [];
        _challengeService.UpdateChallengeAsync(5, Arg.Any<ChallengeFormModel>(), Arg.Any<CancellationToken>())
            .Returns(
                call =>
                {
                    ChallengeFormModel edit = call.Arg<ChallengeFormModel>();
                    saved.Add(new ChallengeFormModel { Title = edit.Title, End = edit.End });
                    return saved.Count == 1
                        ? Task.FromException<Challenge>(new InvalidOperationException("locked"))
                        : Task.FromResult(Challenge());
                });
        IRenderedComponent<EditChallenge> cut = Render<EditChallenge>(p => p.Add(e => e.Id, 5));
        ChallengeForm form = cut.FindComponent<ChallengeForm>().Instance;
        cut.Find(".left-column input[size]").Change("New title");
        form.Challenge.End = s_start.AddDays(30);

        cut.Find("form").Submit();

        IStringLocalizer<EditChallenge> loc = Services.GetRequiredService<IStringLocalizer<EditChallenge>>();
        cut.Find(".locked-error").TextContent.Trim().ShouldBe(loc["LockedByParticipants"]);
        cut.Find(".left-column input[size]").GetAttribute("value").ShouldBe("New title");
        form.Challenge.End.ShouldBe(s_start.AddDays(23));

        cut.Find("form").Submit();

        saved.Count.ShouldBe(2);
        saved[1].Title.ShouldBe("New title");
        saved[1].End.ShouldBe(s_start.AddDays(23));
    }

    [Fact]
    public void Navigating_to_another_athletes_challenge_should_not_show_or_update_it()
    {
        _challengeService.GetChallengeByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Challenge());
        Challenge other = Challenge(new Athlete { Id = 3 });
        other.Id = 6;
        other.Title = "Secret";
        other.CreatedById = 2;
        _challengeService.GetChallengeByIdAsync(6, Arg.Any<CancellationToken>()).Returns(other);
        _challengeService.UpdateChallengeAsync(5, Arg.Any<ChallengeFormModel>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Challenge>(new InvalidOperationException("locked")));
        IRenderedComponent<EditChallenge> cut = Render<EditChallenge>(p => p.Add(e => e.Id, 5));

        cut.Render(p => p.Add(e => e.Id, 6));
        for (int save = 0; save < 2 && cut.FindAll("form").Count > 0; save++) cut.Find("form").Submit();

        cut.Markup.ShouldNotContain("Secret");
        cut.FindAll("form").ShouldBeEmpty();
        _challengeService.DidNotReceive()
            .UpdateChallengeAsync(6, Arg.Any<ChallengeFormModel>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Rejected_edit_should_not_show_a_challenge_the_athlete_does_not_own()
    {
        Challenge reloaded = Challenge(new Athlete { Id = 3 });
        reloaded.Title = "Secret";
        reloaded.CreatedById = 2;
        _challengeService.GetChallengeByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Challenge(), reloaded);
        _challengeService.UpdateChallengeAsync(5, Arg.Any<ChallengeFormModel>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Challenge>(new InvalidOperationException("locked")));
        IRenderedComponent<EditChallenge> cut = Render<EditChallenge>(p => p.Add(e => e.Id, 5));

        Should.Throw<InvalidOperationException>(() => cut.Find("form").Submit());

        cut.Markup.ShouldNotContain("Secret");
    }

    [Fact]
    public void Rejection_message_should_not_follow_to_another_challenge()
    {
        _challengeService.GetChallengeByIdAsync(5, Arg.Any<CancellationToken>())
            .Returns(Challenge(), Challenge(new Athlete { Id = 2 }));
        Challenge next = Challenge();
        next.Id = 7;
        _challengeService.GetChallengeByIdAsync(7, Arg.Any<CancellationToken>()).Returns(next);
        _challengeService.UpdateChallengeAsync(5, Arg.Any<ChallengeFormModel>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Challenge>(new InvalidOperationException("locked")));
        IRenderedComponent<EditChallenge> cut = Render<EditChallenge>(p => p.Add(e => e.Id, 5));
        cut.Find("form").Submit();
        cut.FindAll(".locked-error").ShouldNotBeEmpty();

        cut.Render(p => p.Add(e => e.Id, 7));

        cut.FindAll(".locked-error").ShouldBeEmpty();
    }

    private static Challenge Challenge(params Athlete[] athletes)
    {
        return new Challenge
        {
            Id = 5,
            Title = "December",
            Start = ChallengePeriod.GetStart(s_start, ChallengePeriod.DefaultTimeZoneId),
            End = ChallengePeriod.GetEnd(s_start.AddDays(23), ChallengePeriod.DefaultTimeZoneId),
            Measurement = ChallengeMeasurement.DailyGoal,
            GoalMeasurements = [ChallengeMeasurement.Time],
            CreatedById = 1,
            Athletes = [.. athletes],
        };
    }
}
