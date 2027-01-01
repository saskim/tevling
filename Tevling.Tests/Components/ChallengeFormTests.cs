using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.FeatureManagement;
using NSubstitute;
using Shouldly;
using Tevling.Model;
using Tevling.Services;
using Tevling.Strava;
using Xunit;

namespace Tevling.Components;

public class ChallengeFormTests : BunitContext
{
    private const string MeasurementBoxes = "input[name=goal-measurement]";

    private readonly IChallengeService _challengeService = Substitute.For<IChallengeService>();
    private readonly IFeatureManager _featureManager = Substitute.For<IFeatureManager>();

    public ChallengeFormTests()
    {
        IAuthenticationService authenticationService = Substitute.For<IAuthenticationService>();
        authenticationService.GetCurrentAthleteAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new Athlete { Id = 1 }));
        _challengeService.GetChallengeTemplatesAsync(1, Arg.Any<CancellationToken>()).Returns([]);
        _challengeService.GetChallengeGroupsAsync(1, Arg.Any<CancellationToken>()).Returns([]);
        _featureManager.IsEnabledAsync(Arg.Any<string>()).Returns(true);

        Services.AddSingleton(authenticationService);
        Services.AddSingleton(Substitute.For<IAthleteService>());
        Services.AddSingleton(Substitute.For<IBrowserTime>());
        Services.AddSingleton(_challengeService);
        Services.AddSingleton(_featureManager);
        Services.AddSingleton<ActivityTypeTranslator>();
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Should_show_goal_measurements_and_hide_individual_goal_for_daily_goal()
    {
        IRenderedComponent<ChallengeForm> cut = Render<ChallengeForm>();

        cut.Find("input[value=DailyGoal]").Change("DailyGoal");

        cut.FindAll(MeasurementBoxes).Count.ShouldBe(4);
        CheckedMeasurements(cut).ShouldBe(["Time"]);
        cut.FindAll(".individual-goal").ShouldBeEmpty();
    }

    [Fact]
    public void Should_only_keep_distance_types_when_goals_need_distance()
    {
        Challenge challenge = DailyChallenge();
        challenge.ActivityTypes = [ActivityType.Run, ActivityType.Yoga];
        IRenderedComponent<ChallengeForm> cut = Render<ChallengeForm>(p => p.Add(f => f.EditChallenge, challenge));

        ToggleMeasurement(cut, ChallengeMeasurement.Distance, true);
        ToggleMeasurement(cut, ChallengeMeasurement.Elevation, true);
        ToggleMeasurement(cut, ChallengeMeasurement.Time, false);

        cut.Instance.Challenge.ActivityTypes.ShouldBe([ActivityType.Run]);
        cut.FindAll(".selected-activity-types .selected-activity-type").ShouldHaveSingleItem();
        cut.FindAll(".activity-types-selection .dropdown-item")
            .Count.ShouldBe(Enum.GetValues<ActivityType>().Count(t => t.HasDistance()) - 1);
    }

    [Fact]
    public void Should_require_at_least_one_goal_measurement()
    {
        bool submitted = false;
        IRenderedComponent<ChallengeForm> cut = Render<ChallengeForm>(
            p => p.Add(f => f.EditChallenge, DailyChallenge()).Add(f => f.OnSubmit, _ => submitted = true));

        ToggleMeasurement(cut, ChallengeMeasurement.Time, false);
        cut.Find("form").Submit();

        submitted.ShouldBeFalse();
        cut.Find(".goal-measurement-error").TextContent.Trim().ShouldBe(Text("ChooseGoalMeasurement"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Should_disable_locked_fields_when_someone_has_joined(bool stillParticipating)
    {
        Challenge challenge = DailyChallenge();
        challenge.ActivityTypes = [ActivityType.Run];
        if (stillParticipating) challenge.Athletes = [new Athlete { Id = 2 }];
        else challenge.Goals = [new ChallengeGoal { AthleteId = 2 }];

        IRenderedComponent<ChallengeForm> cut = Render<ChallengeForm>(p => p.Add(f => f.EditChallenge, challenge));

        cut.FindAll("input[value=DailyGoal], input[value=Distance]").ShouldAllBe(e => e.HasAttribute("disabled"));
        cut.FindAll("input[type=date]").ShouldAllBe(e => e.HasAttribute("disabled"));
        cut.FindAll(MeasurementBoxes).ShouldAllBe(e => e.HasAttribute("disabled"));
        cut.FindAll(".activity-types-selection .dropdown").ShouldBeEmpty();
        cut.FindAll(".selected-activity-types i.bi-x").ShouldBeEmpty();
        cut.FindAll("input:not([type])").First().HasAttribute("disabled").ShouldBeFalse();
        cut.Markup.ShouldContain(Text("LockedInfo"));
    }

    [Fact]
    public void Should_not_offer_daily_goal_when_editing_existing_type_with_participants()
    {
        Challenge challenge = DailyChallenge();
        challenge.Measurement = ChallengeMeasurement.Distance;
        challenge.GoalMeasurements = [];
        challenge.Athletes = [new Athlete { Id = 2 }];

        IRenderedComponent<ChallengeForm> cut = Render<ChallengeForm>(p => p.Add(f => f.EditChallenge, challenge));

        cut.FindAll("input[value=DailyGoal]").ShouldBeEmpty();
        cut.FindAll("input[type=date]").ShouldAllBe(e => !e.HasAttribute("disabled"));
    }

    [Fact]
    public void Should_load_goal_measurements_from_template()
    {
        _challengeService.GetChallengeTemplatesAsync(1, Arg.Any<CancellationToken>()).Returns(
            [
                new ChallengeTemplate
                {
                    Title = "Advent",
                    Measurement = ChallengeMeasurement.DailyGoal,
                    GoalMeasurements = [ChallengeMeasurement.Distance],
                },
            ]);
        IRenderedComponent<ChallengeForm> cut = Render<ChallengeForm>();

        cut.Find("select.form-select").Change("0");

        CheckedMeasurements(cut).ShouldBe(["Distance"]);

        cut.Find("a[data-bs-target='#templateCreated']").Click();

        _challengeService.Received().CreateChallengeTemplateAsync(
            Arg.Is<ChallengeTemplate>(
                t => t.GoalMeasurements.SequenceEqual(new[] { ChallengeMeasurement.Distance })),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Should_only_load_daily_goal_templates_when_the_feature_is_enabled(bool enabled)
    {
        _featureManager.IsEnabledAsync(FeatureFlag.DailyGoalChallenges).Returns(enabled);
        _challengeService.GetChallengeTemplatesAsync(1, Arg.Any<CancellationToken>()).Returns(
            [
                new ChallengeTemplate { Title = "Advent", Measurement = ChallengeMeasurement.DailyGoal },
                new ChallengeTemplate { Title = "Summer", Measurement = ChallengeMeasurement.Distance },
            ]);
        IRenderedComponent<ChallengeForm> cut = Render<ChallengeForm>();

        cut.Find("select.form-select option[value='0']").HasAttribute("disabled").ShouldBe(!enabled);
        cut.Find("select.form-select").Change("0");

        cut.Instance.Challenge.Measurement.ShouldBe(
            enabled ? ChallengeMeasurement.DailyGoal : new ChallengeFormModel().Measurement);

        cut.Find("select.form-select").Change("1");

        cut.Instance.Challenge.Title.ShouldBe("Summer");
    }

    private static Challenge DailyChallenge()
    {
        return new Challenge
        {
            Title = "Daily",
            Start = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(1)),
            End = new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.FromHours(1)),
            Measurement = ChallengeMeasurement.DailyGoal,
            GoalMeasurements = [ChallengeMeasurement.Time],
            Athletes = [],
            Goals = [],
            CreatedById = 1,
        };
    }

    private static string[] CheckedMeasurements(IRenderedComponent<ChallengeForm> cut)
    {
        return [.. cut.FindAll(MeasurementBoxes).Where(e => e.HasAttribute("checked"))
            .Select(e => e.GetAttribute("value")!)];
    }

    private static void ToggleMeasurement(
        IRenderedComponent<ChallengeForm> cut,
        ChallengeMeasurement measurement,
        bool value)
    {
        cut.Find($"{MeasurementBoxes}[value={measurement}]").Change(value);
    }

    private string Text(string key)
    {
        return Services.GetRequiredService<IStringLocalizer<ChallengeForm>>()[key];
    }
}
