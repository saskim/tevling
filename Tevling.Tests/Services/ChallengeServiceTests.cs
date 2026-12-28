using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Tevling.Data;
using Tevling.Model;
using Tevling.Strava;
using Xunit;
using Athlete = Tevling.Model.Athlete;

namespace Tevling.Services;

public class ChallengeServiceTests
{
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
        ChallengeService service = new(
            NullLogger<ChallengeService>.Instance, factory, Substitute.For<INotificationService>());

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

    private static ChallengeService CreateSut(IDbContextFactory<DataContext> dataContextFactory)
    {
        return new ChallengeService(
            Substitute.For<ILogger<ChallengeService>>(),
            dataContextFactory,
            Substitute.For<INotificationService>());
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
