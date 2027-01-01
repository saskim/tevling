using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;
using Tevling.Model;
using Tevling.Strava;
using Xunit;

namespace Tevling.Data;

public class ChallengeGoalTests
{
    [Fact]
    public async Task Goal_should_be_stored_and_deleted_with_challenge()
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

        int challengeId;
        int athleteId;

        await using (DataContext dataContext = new(options))
        {
            Athlete creator = new() { Name = "Ola" };
            Athlete athlete = new() { Name = "Kari" };
            Challenge challenge = new()
            {
                Title = "Daily",
                Measurement = ChallengeMeasurement.DailyGoal,
                GoalMeasurements = [ChallengeMeasurement.Time],
                CreatedBy = creator,
            };
            dataContext.AddRange(athlete, challenge);
            await dataContext.SaveChangesAsync(ct);
            challengeId = challenge.Id;
            athleteId = athlete.Id;

            dataContext.Add(
                new ChallengeGoal
                {
                    ChallengeId = challengeId,
                    AthleteId = athleteId,
                    RestDays = [DayOfWeek.Sunday],
                    ActivityTypes = [ActivityType.Run],
                    MinutesPerDay = 30,
                    CaloriesPerDay = 200,
                });
            await dataContext.SaveChangesAsync(ct);
        }

        await using (DataContext dataContext = new(options))
        {
            Challenge stored = await dataContext.Challenges
                .Include(c => c.Goals)
                .SingleAsync(c => c.Id == challengeId, ct);

            stored.GoalMeasurements.ShouldBe([ChallengeMeasurement.Time]);
            ChallengeGoal goal = stored.Goals!.ShouldHaveSingleItem();
            goal.RestDays.ShouldBe([DayOfWeek.Sunday]);
            goal.ActivityTypes.ShouldBe([ActivityType.Run]);
            goal.MinutesPerDay.ShouldBe(30);
            goal.CaloriesPerDay.ShouldBe(200);
        }

        await using (DataContext dataContext = new(options))
        {
            dataContext.Add(new ChallengeGoal { ChallengeId = challengeId, AthleteId = athleteId });

            await Should.ThrowAsync<DbUpdateException>(() => dataContext.SaveChangesAsync(ct));
        }

        await using (DataContext dataContext = new(options))
        {
            Challenge challenge = await dataContext.Challenges.SingleAsync(c => c.Id == challengeId, ct);
            await dataContext.RemoveChallengeAsync(challenge, ct);

            (await dataContext.Set<ChallengeGoal>().CountAsync(ct)).ShouldBe(0);
        }
    }

    [Fact]
    public async Task Existing_rows_should_get_empty_goal_measurements()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using SqliteConnection connection = new("DataSource=:memory:");
        await connection.OpenAsync(ct);
        DbContextOptions<DataContext> options = new DbContextOptionsBuilder<DataContext>()
            .UseSqlite(connection)
            .Options;

        await using (DataContext dataContext = new(options))
        {
            await dataContext.GetService<IMigrator>().MigrateAsync("ChallengeTimeZone", ct);
            await dataContext.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO Athletes (Id, StravaId, Name, AccessToken, RefreshToken, AccessTokenExpiry, Created,
                    HasImportedActivities)
                VALUES (1, 1, 'Kari', '', '', '2026-01-01 00:00:00+00:00', 0, 0);
                INSERT INTO Challenges (Id, Title, Description, Start, End, Measurement, ActivityTypes, Created,
                    IsPrivate, CreatedById)
                VALUES (1, 'Old', '', 0, 0, 0, '[]', '2026-01-01 00:00:00+00:00', 0, 1);
                INSERT INTO ChallengeTemplates (Id, Title, Description, Measurement, ActivityTypes, Created,
                    IsPrivate, CreatedById)
                VALUES (1, 'Old', '', 0, '[]', 0, 0, 1);
                """,
                ct);

            await dataContext.Database.MigrateAsync(ct);

            (await dataContext.Challenges.SingleAsync(ct)).GoalMeasurements.ShouldBeEmpty();
            (await dataContext.ChallengeTemplates.SingleAsync(ct)).GoalMeasurements.ShouldBeEmpty();
        }
    }
}
