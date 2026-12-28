using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using Tevling.Data;
using Tevling.Model;
using Xunit;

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
}
