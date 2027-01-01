using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using Tevling.Data;
using Tevling.Model;
using Tevling.Strava;
using Tevling.Utils;
using Xunit;
using Athlete = Tevling.Model.Athlete;

namespace Tevling.Services;

public class ChallengeServiceTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 14, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetChallengesAsync_should_return_only_joined_challenges()
    {

    }

    [Fact]
    public async Task GetChallengesAsync_should_not_return_private_challenges()
    {

    }

    [Fact]
    public async Task GetChallengesAsync_should_return_private_challenges_if_invited()
    {

    }

    [Fact]
    public async Task GetChallengesAsync_should_return_authored_and_joined_challenges()
    {

    }

    [Fact]
    public async Task GetChallengesAsync_should_search_challenges_by_title()
    {

    }

    // Uses SQLite since the way dates are compared in the database matters here.
    [Theory]
    [InlineData("2026-09-30T21:59:59Z", false)]
    [InlineData("2026-09-30T22:00:00Z", true)]
    [InlineData("2026-12-31T22:59:59Z", true)]
    [InlineData("2026-12-31T23:00:00Z", false)]
    public async Task Challenge_should_only_count_activities_within_the_creators_days(string activityStart, bool counted)
    {
        await using SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        SqliteDataContextFactory factory = new(connection);
        ChallengeService service = CreateSut(factory);

        Athlete athlete;
        await using (DataContext dataContext = factory.CreateDbContext())
        {
            await dataContext.InitAsync();
            athlete = await dataContext.AddAthleteAsync(new Athlete { Name = "Athlete" });
            await dataContext.AddActivityAsync(new Activity
            {
                AthleteId = athlete.Id,
                Details = new ActivityDetails
                {
                    Name = "Run",
                    Type = ActivityType.Run,
                    StartDate = DateTimeOffset.Parse(activityStart),
                    DistanceInMeters = 5000,
                },
            });
        }

        Challenge challenge = await service.CreateChallengeAsync(new ChallengeFormModel
        {
            Title = "Q4",
            Start = new DateOnly(2026, 10, 1),
            End = new DateOnly(2026, 12, 31),
            TimeZoneId = "Europe/Oslo",
            Measurement = ChallengeMeasurement.Distance,
            CreatedBy = athlete.Id,
        });
        await service.JoinChallengeAsync(athlete.Id, challenge.Id);

        ScoreBoard scoreBoard = await service.GetScoreBoardAsync(challenge.Id);
        Athlete? winner = await service.DrawChallengeWinnerAsync(challenge.Id);

        (scoreBoard.Scores.Single().ScoreValue > 0).ShouldBe(counted);
        (winner is not null).ShouldBe(counted);
    }

    [Theory]
    [InlineData(ChallengeMeasurement.Distance, 10f, "10 km")]
    [InlineData(ChallengeMeasurement.Time, 0.5f, "0:50:00")]
    [InlineData(ChallengeMeasurement.Elevation, 100f, "100 m")]
    [InlineData(ChallengeMeasurement.Calories, 200f, "200 kcal")]
    public async Task GetScoreBoardAsync_should_score_existing_types(
        ChallengeMeasurement measurement,
        float individualGoal,
        string expectedScore)
    {
        IDbContextFactory<DataContext> dataContextFactory = new InMemoryDataContextFactory();
        int challengeId = await SeedExistingChallenge(dataContextFactory, measurement, individualGoal);

        ChallengeService sut = CreateSut(dataContextFactory);
        ScoreBoard scoreBoard = await sut.GetScoreBoardAsync(challengeId, TestContext.Current.CancellationToken);

        scoreBoard.Scores.ShouldHaveSingleItem().Score.ShouldBe(expectedScore);
    }

    [Theory]
    [InlineData(ChallengeMeasurement.Distance, 10f, 10, 10)]
    [InlineData(ChallengeMeasurement.Time, 0.5f, 10, 10)]
    [InlineData(ChallengeMeasurement.Elevation, 100f, 4, 10)]
    [InlineData(ChallengeMeasurement.Calories, 200f, 4, 10)]
    public async Task GetChallengeTicketsAsync_should_count_tickets_for_existing_types(
        ChallengeMeasurement measurement,
        float individualGoal,
        int expectedTickets,
        int expectedBonus)
    {
        IDbContextFactory<DataContext> dataContextFactory = new InMemoryDataContextFactory();
        int challengeId = await SeedExistingChallenge(dataContextFactory, measurement, individualGoal);

        ChallengeService sut = CreateSut(dataContextFactory);
        IReadOnlyList<AthleteTickets> tickets =
            await sut.GetChallengeTicketsAsync(challengeId, TestContext.Current.CancellationToken);

        AthleteTickets ticket = tickets.ShouldHaveSingleItem();
        ticket.BaseTickets.ShouldBe(expectedTickets);
        ticket.BonusTickets.ShouldBe(expectedBonus);
    }

    [Fact]
    public async Task JoinChallengeAsync_should_store_goal()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(
            factory,
            c => c.GoalMeasurements =
            [
                ChallengeMeasurement.Time, ChallengeMeasurement.Distance, ChallengeMeasurement.Elevation,
                ChallengeMeasurement.Calories,
            ]);
        ChallengeGoalFormModel goal = new()
        {
            ActivityTypes = [ActivityType.Run, ActivityType.Yoga],
            RestDays = [DayOfWeek.Sunday],
            MinutesPerDay = 30,
            KilometersPerDay = 3.5f,
            MetersElevationPerDay = 100,
            CaloriesPerDay = 200,
        };
        ChallengeService sut = CreateSut(factory);

        await sut.JoinChallengeAsync(athleteId, challengeId, goal, ct);

        ChallengeGoal stored = (await sut.GetGoalAsync(athleteId, challengeId, ct)).ShouldNotBeNull();
        stored.ActivityTypes.ShouldBe([ActivityType.Run, ActivityType.Yoga]);
        stored.RestDays.ShouldBe([DayOfWeek.Sunday]);
        stored.MinutesPerDay.ShouldBe(30);
        stored.KilometersPerDay.ShouldBe(3.5f);
        stored.MetersElevationPerDay.ShouldBe(100);
        stored.CaloriesPerDay.ShouldBe(200);
        (await sut.GetChallengeByIdAsync(challengeId, ct))!.Athletes!.ShouldHaveSingleItem().Id.ShouldBe(athleteId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task JoinChallengeAsync_should_reject_missing_or_invalid_goal(bool invalid)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        ChallengeService sut = CreateSut(factory);

        await Should.ThrowAsync<InvalidOperationException>(
            () => sut.JoinChallengeAsync(athleteId, challengeId, invalid ? Goal(minutes: 0) : null, ct));

        (await sut.GetGoalAsync(athleteId, challengeId, ct)).ShouldBeNull();
        (await sut.GetChallengeByIdAsync(challengeId, ct))!.Athletes!.ShouldBeEmpty();
    }

    [Fact]
    public async Task JoinChallengeAsync_should_reject_second_join()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);

        await Should.ThrowAsync<InvalidOperationException>(
            () => sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct));

        await using DataContext dataContext = factory.CreateDbContext();
        (await dataContext.ChallengeGoals.CountAsync(ct)).ShouldBe(1);
    }

    [Fact]
    public async Task JoinChallengeAsync_should_report_simultaneous_join_as_invalid()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using SqliteConnection connection = new("DataSource=:memory:");
        await connection.OpenAsync(ct);
        DbContextOptions<DataContext> options = new DbContextOptionsBuilder<DataContext>()
            .UseSqlite(connection)
            .Options;
        await using (DataContext dataContext = new(options))
        {
            await dataContext.Database.MigrateAsync(ct);
        }

        OtherTabJoinsFirst interceptor = new(options);
        IDbContextFactory<DataContext> factory = Substitute.For<IDbContextFactory<DataContext>>();
        factory.CreateDbContextAsync(Arg.Any<CancellationToken>()).Returns(
            _ => new DataContext(
                new DbContextOptionsBuilder<DataContext>(options).AddInterceptors(interceptor).Options));

        (int challengeId, int athleteId) = await SeedDailyChallenge(new OptionsFactory(options));
        interceptor.Goal = new ChallengeGoal { ChallengeId = challengeId, AthleteId = athleteId };
        ChallengeService sut = CreateSut(factory);

        await Should.ThrowAsync<InvalidOperationException>(
            () => sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct));
    }

    [Fact]
    public async Task JoinChallengeAsync_should_work_without_goal_for_existing_types()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(
            factory,
            c => c.Measurement = ChallengeMeasurement.Distance);
        ChallengeService sut = CreateSut(factory);

        Challenge challenge = await sut.JoinChallengeAsync(athleteId, challengeId, ct: ct);

        challenge.Athletes!.ShouldHaveSingleItem().Id.ShouldBe(athleteId);
    }

    [Fact]
    public async Task LeaveChallengeAsync_should_keep_goal()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        await AddRuns(factory, athleteId, 1);
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);

        await sut.LeaveChallengeAsync(athleteId, challengeId, ct);

        (await sut.GetGoalAsync(athleteId, challengeId, ct)).ShouldNotBeNull();
        (await sut.GetDailyGoalStandingsAsync(challengeId, ct)).ShouldBeEmpty();
        (await sut.GetChallengeTicketsAsync(challengeId, ct)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task JoinChallengeAsync_should_reuse_goal_when_rejoining(bool withNewGoal)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        await AddRuns(factory, athleteId, 1, 2, 3);
        ChallengeService sut = CreateSut(factory);
        ChallengeGoalFormModel goal = Goal();
        goal.RestDays = [DayOfWeek.Thursday];
        await sut.JoinChallengeAsync(athleteId, challengeId, goal, ct);
        await sut.LeaveChallengeAsync(athleteId, challengeId, ct);
        // Only a rest day remains on the last day, which is a Thursday
        ChallengeService later = CreateSut(factory, new DateTimeOffset(2026, 12, 24, 11, 0, 0, TimeSpan.Zero));

        await later.JoinChallengeAsync(athleteId, challengeId, withNewGoal ? Goal(minutes: 5) : null, ct);

        (await later.GetGoalAsync(athleteId, challengeId, ct))!.MinutesPerDay.ShouldBe(30);
        DailyGoalStanding standing = (await later.GetDailyGoalStandingsAsync(challengeId, ct)).ShouldHaveSingleItem();
        standing.Progress.CompletedDays.ShouldBe(2); // The 3rd is a Thursday, and thus a rest day
        await using DataContext dataContext = factory.CreateDbContext();
        (await dataContext.ChallengeGoals.CountAsync(ct)).ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task JoinChallengeAsync_should_reject_ended_challenge(bool hasJoinedBefore)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        if (hasJoinedBefore)
        {
            ChallengeService earlier = CreateSut(factory);
            await earlier.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);
            await earlier.LeaveChallengeAsync(athleteId, challengeId, ct);
        }

        ChallengeService sut = CreateSut(factory, new DateTimeOffset(2026, 12, 25, 11, 0, 0, TimeSpan.Zero));

        await Should.ThrowAsync<InvalidOperationException>(
            () => sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct));
    }

    [Fact]
    public async Task UpdateGoalActivityTypesAsync_should_count_new_types_on_all_days()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        await AddRuns(factory, athleteId, 1, 2);
        ChallengeService sut = CreateSut(factory);
        ChallengeGoalFormModel goal = Goal();
        goal.ActivityTypes = [ActivityType.Yoga];
        goal.RestDays = [DayOfWeek.Sunday];
        await sut.JoinChallengeAsync(athleteId, challengeId, goal, ct);

        await sut.UpdateGoalActivityTypesAsync(athleteId, challengeId, [ActivityType.Yoga, ActivityType.Run], ct);

        ChallengeGoal stored = (await sut.GetGoalAsync(athleteId, challengeId, ct))!;
        stored.ActivityTypes.ShouldBe([ActivityType.Yoga, ActivityType.Run]);
        stored.MinutesPerDay.ShouldBe(30);
        stored.RestDays.ShouldBe([DayOfWeek.Sunday]);
        (await sut.GetDailyGoalStandingsAsync(challengeId, ct)).ShouldHaveSingleItem()
            .Progress.CompletedDays.ShouldBe(2);
    }

    [Theory]
    [InlineData("no types")]
    [InlineData("type not allowed")]
    [InlineData("no distance for a distance goal")]
    [InlineData("has left")]
    [InlineData("ended")]
    public async Task UpdateGoalActivityTypesAsync_should_reject(string reason)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(
            factory,
            c =>
            {
                c.GoalMeasurements = [ChallengeMeasurement.Distance];
                c.ActivityTypes = [ActivityType.Run, ActivityType.Ride, ActivityType.Yoga];
            });
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(
            athleteId,
            challengeId,
            new ChallengeGoalFormModel { ActivityTypes = [ActivityType.Run], KilometersPerDay = 3 },
            ct);
        if (reason == "has left") await sut.LeaveChallengeAsync(athleteId, challengeId, ct);
        if (reason == "ended") sut = CreateSut(factory, new DateTimeOffset(2026, 12, 25, 11, 0, 0, TimeSpan.Zero));
        ActivityType[] types = reason switch
        {
            "no types" => [],
            "type not allowed" => [ActivityType.Swim],
            "no distance for a distance goal" => [ActivityType.Yoga],
            _ => [ActivityType.Ride],
        };

        await Should.ThrowAsync<InvalidOperationException>(
            () => sut.UpdateGoalActivityTypesAsync(athleteId, challengeId, types, ct));

        (await sut.GetGoalAsync(athleteId, challengeId, ct))!.ActivityTypes.ShouldBe([ActivityType.Run]);
    }

    [Theory]
    [InlineData("type", false)]
    [InlineData("start", false)]
    [InlineData("end", false)]
    [InlineData("time zone", false)]
    [InlineData("measurements", false)]
    [InlineData("activity types", false)]
    [InlineData("type", true)]
    [InlineData("start", true)]
    [InlineData("end", true)]
    [InlineData("measurements", true)]
    [InlineData("activity types", true)]
    public async Task UpdateChallengeAsync_should_reject_locked_fields(string field, bool hasLeft)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);
        if (hasLeft) await sut.LeaveChallengeAsync(athleteId, challengeId, ct);

        ChallengeFormModel edit = await EditModel(sut, challengeId);
        switch (field)
        {
            case "type":
                edit.Measurement = ChallengeMeasurement.Distance;
                break;
            case "start":
                edit.Start = edit.Start.AddDays(1);
                break;
            case "end":
                edit.End = edit.End.AddDays(1);
                break;
            case "time zone":
                edit.TimeZoneId = "America/New_York";
                break;
            case "measurements":
                edit.GoalMeasurements = [ChallengeMeasurement.Time, ChallengeMeasurement.Calories];
                break;
            case "activity types":
                edit.ActivityTypes = [ActivityType.Run];
                break;
        }

        await Should.ThrowAsync<InvalidOperationException>(() => sut.UpdateChallengeAsync(challengeId, edit, ct));
    }

    [Fact]
    public async Task UpdateChallengeAsync_should_allow_title_and_description_when_joined()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(
            factory,
            c => c.ActivityTypes = [ActivityType.Run, ActivityType.Walk]);
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);
        ChallengeFormModel edit = await EditModel(sut, challengeId);
        edit.Title = "New title";
        edit.Description = "New description";
        edit.ActivityTypes = [ActivityType.Walk, ActivityType.Run];

        await sut.UpdateChallengeAsync(challengeId, edit, ct);

        Challenge challenge = (await sut.GetChallengeByIdAsync(challengeId, ct))!;
        challenge.Title.ShouldBe("New title");
        challenge.Description.ShouldBe("New description");
    }

    [Fact]
    public async Task UpdateChallengeAsync_should_reject_change_to_daily_goal_when_joined()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(
            factory,
            c => c.Measurement = ChallengeMeasurement.Distance);
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(athleteId, challengeId, ct: ct);
        ChallengeFormModel edit = await EditModel(sut, challengeId);
        edit.Measurement = ChallengeMeasurement.DailyGoal;
        edit.GoalMeasurements = [ChallengeMeasurement.Time];

        await Should.ThrowAsync<InvalidOperationException>(() => sut.UpdateChallengeAsync(challengeId, edit, ct));
    }

    [Fact]
    public async Task CreateChallengeAsync_should_ignore_individual_goal_for_daily_goal()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        ChallengeService sut = CreateSut(factory);
        ChallengeFormModel model = new()
        {
            Title = "Daily",
            Start = new DateOnly(2026, 12, 14),
            End = new DateOnly(2026, 12, 24),
            Measurement = ChallengeMeasurement.DailyGoal,
            IndividualGoal = 10,
            GoalMeasurements = [ChallengeMeasurement.Time, ChallengeMeasurement.Distance],
        };

        Challenge challenge = await sut.CreateChallengeAsync(model, ct);

        challenge.IndividualGoal.ShouldBeNull();
        challenge.GoalMeasurements.ShouldBe([ChallengeMeasurement.Time, ChallengeMeasurement.Distance]);
        model.GoalMeasurements = [];
        await Should.ThrowAsync<InvalidOperationException>(() => sut.CreateChallengeAsync(model, ct));
    }

    [Fact]
    public async Task GetDailyGoalStandingsAsync_should_rank_athletes()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        int otherId = await AddAthlete(factory, "Anne");
        await AddRuns(factory, athleteId, 1, 2);
        await AddRuns(factory, otherId, 1);
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(otherId, challengeId, Goal(), ct);
        await sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);

        IReadOnlyList<DailyGoalStanding> standings = await sut.GetDailyGoalStandingsAsync(challengeId, ct);

        standings.Select(s => s.Athlete.Name).ShouldBe(["Kari", "Anne"]);
        standings.Select(s => s.Progress.CompletedDays).ShouldBe([2, 1]);
    }

    [Fact]
    public async Task GetScoreBoardAsync_should_return_share_for_daily_goal()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        await AddRuns(factory, athleteId, 1, 2, 3, 4, 5, 7, 8, 9, 10, 14);
        ChallengeService sut = CreateSut(factory);
        ChallengeGoalFormModel goal = Goal();
        goal.RestDays = [DayOfWeek.Sunday];
        await sut.JoinChallengeAsync(athleteId, challengeId, goal, ct);

        ScoreBoard scoreBoard = await sut.GetScoreBoardAsync(challengeId, ct);

        AthleteScore score = scoreBoard.Scores.ShouldHaveSingleItem();
        score.Score.ShouldBe("83 %");
        score.ScoreValue.ShouldBe(83.3f, 0.05f);
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(24, 24, 10)]
    [InlineData(23, 23, 0)]
    public async Task GetChallengeTicketsAsync_should_give_one_ticket_per_completed_day(
        int completedUpTo,
        int expectedTickets,
        int expectedBonus)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        await AddRuns(factory, athleteId, completedUpTo == 0 ? [1, 2, 3] : [.. Enumerable.Range(1, completedUpTo)]);
        // Joining on the last day makes no difference
        ChallengeService sut = CreateSut(factory, new DateTimeOffset(2026, 12, 24, 20, 0, 0, TimeSpan.Zero));
        await sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);

        AthleteTickets tickets = (await sut.GetChallengeTicketsAsync(challengeId, ct)).ShouldHaveSingleItem();

        tickets.BaseTickets.ShouldBe(expectedTickets);
        tickets.BonusTickets.ShouldBe(expectedBonus);
    }

    [Fact]
    public async Task DrawChallengeWinnerAsync_should_draw_winner_of_daily_goal()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory);
        int otherId = await AddAthlete(factory, "Anne");
        await AddRuns(factory, athleteId, 1);
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(otherId, challengeId, Goal(), ct);
        await sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);

        Athlete? winner = await sut.DrawChallengeWinnerAsync(challengeId, ct);

        winner.ShouldNotBeNull().Id.ShouldBe(athleteId);
        (await sut.GetChallengeByIdAsync(challengeId, ct))!.WinnerId.ShouldBe(athleteId);
    }

    // The database compares start dates as local time, so this needs a real database
    [Theory]
    [InlineData("Europe/Oslo")]
    [InlineData("America/New_York")]
    [InlineData("Pacific/Auckland")]
    public async Task GetDailyGoalStandingsAsync_should_count_first_and_last_day_in_any_time_zone(string timeZoneId)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using SqliteConnection connection = new("DataSource=:memory:");
        IDbContextFactory<DataContext> factory = await CreateSqliteFactory(connection);
        DateTimeOffset start = ChallengePeriod.GetStart(new DateOnly(2026, 12, 1), timeZoneId);
        DateTimeOffset end = ChallengePeriod.GetEnd(new DateOnly(2026, 12, 24), timeZoneId);
        (int challengeId, int athleteId) = await SeedDailyChallenge(
            factory,
            c => (c.Start, c.End, c.TimeZoneId) = (start, end, timeZoneId));
        TimeSpan west = TimeSpan.FromHours(-12);
        TimeSpan east = TimeSpan.FromHours(14);
        await AddActivities(
            factory,
            athleteId,
            // Just before and just after midnight at the start of the first day
            start.AddMinutes(-1).ToOffset(east),
            start.AddMinutes(1).ToOffset(west),
            // Just before and just after midnight at the end of the last day
            end.AddMinutes(-1).ToOffset(east),
            end.AddMinutes(1).ToOffset(west));
        ChallengeService sut = CreateSut(factory, end.AddMinutes(-1));
        await sut.JoinChallengeAsync(athleteId, challengeId, Goal(), ct);

        DailyGoalStanding standing = (await sut.GetDailyGoalStandingsAsync(challengeId, ct)).ShouldHaveSingleItem();
        AthleteTickets tickets = (await sut.GetChallengeTicketsAsync(challengeId, ct)).ShouldHaveSingleItem();

        standing.Progress.CompletedDays.ShouldBe(2);
        tickets.BaseTickets.ShouldBe(standing.Progress.CompletedDays);
    }

    [Theory]
    [InlineData(ChallengeMeasurement.Time)]
    [InlineData(ChallengeMeasurement.DailyGoal)]
    public async Task Tickets_and_draw_should_only_load_activities_near_the_challenge(ChallengeMeasurement measurement)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using SqliteConnection connection = new("DataSource=:memory:");
        ActivityWatcher watcher = new();
        IDbContextFactory<DataContext> factory = await CreateSqliteFactory(connection, watcher);
        (int challengeId, int athleteId) = await SeedDailyChallenge(factory, c => c.Measurement = measurement);
        await AddActivities(
            factory,
            athleteId,
            new DateTimeOffset(2025, 12, 10, 9, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 12, 10, 9, 0, 0, TimeSpan.Zero));
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(
            athleteId,
            challengeId,
            measurement == ChallengeMeasurement.DailyGoal ? Goal() : null,
            ct);

        watcher.Loaded = 0;
        await sut.GetChallengeTicketsAsync(challengeId, ct);
        watcher.Loaded.ShouldBe(1);

        watcher.Loaded = 0;
        Athlete? winner = await sut.DrawChallengeWinnerAsync(challengeId, ct);
        watcher.Loaded.ShouldBe(1);
        watcher.TrackedWhenSaving.ShouldBe(0);
        winner.ShouldNotBeNull().Id.ShouldBe(athleteId);
        (await sut.GetChallengeByIdAsync(challengeId, ct))!.WinnerId.ShouldBe(athleteId);
    }

    // The database compares start dates as local time, so this needs a real database
    [Fact]
    public async Task GetChallengeTicketsAsync_should_compare_exact_times_in_any_time_zone()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using SqliteConnection connection = new("DataSource=:memory:");
        IDbContextFactory<DataContext> factory = await CreateSqliteFactory(connection);
        (int challengeId, int athleteId) =
            await SeedDailyChallenge(factory, c => c.Measurement = ChallengeMeasurement.Time);
        DateTimeOffset start = new(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(1));
        DateTimeOffset end = new(2026, 12, 25, 0, 0, 0, TimeSpan.FromHours(1));
        TimeSpan west = TimeSpan.FromHours(-12);
        TimeSpan east = TimeSpan.FromHours(14);
        // The challenge lasts from exactly the start until just before the end
        await AddActivities(
            factory,
            athleteId,
            start.AddMinutes(-1).ToOffset(east),
            start.ToOffset(west),
            end.AddMinutes(-1).ToOffset(east),
            end.ToOffset(west));
        ChallengeService sut = CreateSut(factory);
        await sut.JoinChallengeAsync(athleteId, challengeId, ct: ct);

        AthleteTickets tickets = (await sut.GetChallengeTicketsAsync(challengeId, ct)).ShouldHaveSingleItem();

        tickets.BaseTickets.ShouldBe(12);
    }

    [Fact]
    public async Task GetChallengesAsync_should_filter_daily_goal_challenges()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int _, int athleteId) = await SeedDailyChallenge(
            factory,
            c => c.End = ChallengePeriod.GetEnd(new DateOnly(2026, 12, 13), c.TimeZoneId));
        ChallengeService sut = CreateSut(factory);
        ChallengeFilter filter = new(null, null, IncludeOutdatedChallenges: false);

        (await sut.GetChallengesAsync(athleteId, filter, ct: ct)).ShouldHaveSingleItem();
        (await sut.GetChallengesAsync(athleteId, filter with { IncludeDailyGoalChallenges = false }, ct: ct))
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task GetRecentActivitiesAsync_should_return_last_30_days()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        InMemoryDataContextFactory factory = new();
        (int _, int athleteId) = await SeedDailyChallenge(factory);
        await AddActivities(
            factory,
            athleteId,
            new DateTimeOffset(2026, 11, 13, 11, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 14, 11, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 13, 11, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
        ChallengeService sut = CreateSut(factory);

        Activity[] activities = await sut.GetRecentActivitiesAsync(athleteId, "Europe/Oslo", ct);

        activities.Select(a => (a.Details.StartDate.Month, a.Details.StartDate.Day)).Order()
            .ShouldBe([(11, 14), (12, 13)]);
    }

    private static ChallengeService CreateSut(
        IDbContextFactory<DataContext> dataContextFactory,
        DateTimeOffset? now = null)
    {
        return new ChallengeService(
            Substitute.For<ILogger<ChallengeService>>(),
            dataContextFactory,
            Substitute.For<INotificationService>(),
            new FixedTimeProvider(now ?? s_now));
    }

    private static async Task<IDbContextFactory<DataContext>> CreateSqliteFactory(
        SqliteConnection connection,
        params IInterceptor[] interceptors)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await connection.OpenAsync(ct);
        DbContextOptions<DataContext> options = new DbContextOptionsBuilder<DataContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptors)
            .Options;

        await using DataContext dataContext = new(options);
        await dataContext.Database.MigrateAsync(ct);

        return new OptionsFactory(options);
    }

    // 1.-24. December 2026, not joined by anyone
    private static async Task<(int ChallengeId, int AthleteId)> SeedDailyChallenge(
        IDbContextFactory<DataContext> dataContextFactory,
        Action<Challenge>? configure = null)
    {
        await using DataContext dataContext =
            await dataContextFactory.CreateDbContextAsync(TestContext.Current.CancellationToken);

        DateTimeOffset created = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Athlete athlete = new() { Name = "Kari", Created = created };
        Challenge challenge = new()
        {
            Title = "Daily",
            Start = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(1)),
            End = new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.FromHours(1)),
            Measurement = ChallengeMeasurement.DailyGoal,
            GoalMeasurements = [ChallengeMeasurement.Time],
            CreatedBy = new Athlete { Name = "Ola", Created = created },
        };
        configure?.Invoke(challenge);

        dataContext.AddRange(athlete, challenge);
        await dataContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (challenge.Id, athlete.Id);
    }

    private static async Task<int> AddAthlete(IDbContextFactory<DataContext> dataContextFactory, string name)
    {
        await using DataContext dataContext =
            await dataContextFactory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Athlete athlete = await dataContext.AddAthleteAsync(
            new Athlete { Name = name, Created = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) },
            TestContext.Current.CancellationToken);
        return athlete.Id;
    }

    private static Task AddRuns(
        IDbContextFactory<DataContext> dataContextFactory,
        int athleteId,
        params int[] decemberDays)
    {
        return AddActivities(
            dataContextFactory,
            athleteId,
            [.. decemberDays.Select(day => new DateTimeOffset(2026, 12, day, 9, 0, 0, TimeSpan.Zero))]);
    }

    private static async Task AddActivities(
        IDbContextFactory<DataContext> dataContextFactory,
        int athleteId,
        params DateTimeOffset[] startDates)
    {
        await using DataContext dataContext =
            await dataContextFactory.CreateDbContextAsync(TestContext.Current.CancellationToken);

        foreach (DateTimeOffset startDate in startDates)
        {
            dataContext.Add(
                new Activity
                {
                    AthleteId = athleteId,
                    Details = new ActivityDetails
                    {
                        StartDate = startDate,
                        Type = ActivityType.Run,
                        MovingTimeInSeconds = 1800,
                    },
                });
        }

        await dataContext.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static ChallengeGoalFormModel Goal(int minutes = 30)
    {
        return new ChallengeGoalFormModel { ActivityTypes = [ActivityType.Run], MinutesPerDay = minutes };
    }

    private static async Task<ChallengeFormModel> EditModel(ChallengeService sut, int challengeId)
    {
        Challenge challenge =
            (await sut.GetChallengeByIdAsync(challengeId, TestContext.Current.CancellationToken))!;

        return new ChallengeFormModel
        {
            Title = challenge.Title,
            Description = challenge.Description,
            Start = challenge.StartDate,
            End = challenge.EndDate,
            TimeZoneId = challenge.TimeZoneId,
            Measurement = challenge.Measurement,
            GoalMeasurements = [.. challenge.GoalMeasurements],
            ActivityTypes = [.. challenge.ActivityTypes],
            CreatedBy = challenge.CreatedById,
        };
    }

    private sealed class OptionsFactory(DbContextOptions<DataContext> options) : IDbContextFactory<DataContext>
    {
        public DataContext CreateDbContext()
        {
            return new DataContext(options);
        }
    }

    // Stores the same goal right before the service saves, as a simultaneous request would
    private sealed class OtherTabJoinsFirst(DbContextOptions<DataContext> options) : SaveChangesInterceptor
    {
        public ChallengeGoal? Goal { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Goal != null)
            {
                await using DataContext dataContext = new(options);
                dataContext.Add(Goal);
                Goal = null;
                await dataContext.SaveChangesAsync(cancellationToken);
            }

            return result;
        }
    }

    private sealed class ActivityWatcher : SaveChangesInterceptor, IMaterializationInterceptor
    {
        public int Loaded { get; set; }
        public int TrackedWhenSaving { get; private set; }

        public object InitializedInstance(MaterializationInterceptionData materializationData, object instance)
        {
            if (instance is Activity) Loaded++;
            return instance;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            TrackedWhenSaving = eventData.Context!.ChangeTracker.Entries<Activity>().Count();
            return ValueTask.FromResult(result);
        }
    }

    private static async Task<int> SeedExistingChallenge(
        IDbContextFactory<DataContext> dataContextFactory,
        ChallengeMeasurement measurement,
        float individualGoal)
    {
        await using DataContext dataContext =
            await dataContextFactory.CreateDbContextAsync(TestContext.Current.CancellationToken);

        DateTimeOffset start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        DateTimeOffset end = new(2026, 1, 31, 0, 0, 0, TimeSpan.Zero);
        Athlete athlete = new() { Name = "Kari" };

        // Two activities inside the period and one after it, which must not count
        athlete.Activities =
        [
            .. new[] { start.AddDays(1), start.AddDays(2), end.AddDays(1) }.Select(
                date => new Activity
                {
                    Details = new ActivityDetails
                    {
                        StartDate = date,
                        DistanceInMeters = 5000,
                        MovingTimeInSeconds = 1500,
                        TotalElevationGain = 50,
                        Calories = 100,
                    },
                }),
        ];

        Challenge challenge = new()
        {
            Title = "Existing",
            Start = start,
            End = end,
            Measurement = measurement,
            IndividualGoal = individualGoal,
            CreatedBy = athlete,
            Athletes = [athlete],
        };

        dataContext.Add(challenge);
        await dataContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        return challenge.Id;
    }

    private class SqliteDataContextFactory(SqliteConnection connection) : IDbContextFactory<DataContext>
    {
        public DataContext CreateDbContext()
        {
            return new DataContext(new DbContextOptionsBuilder<DataContext>().UseSqlite(connection).Options);
        }
    }
}
