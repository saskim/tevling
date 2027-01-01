using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tevling.Migrations
{
    /// <inheritdoc />
    public partial class DailyGoal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GoalMeasurements",
                table: "ChallengeTemplates",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "GoalMeasurements",
                table: "Challenges",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.CreateTable(
                name: "ChallengeGoals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ChallengeId = table.Column<int>(type: "INTEGER", nullable: false),
                    AthleteId = table.Column<int>(type: "INTEGER", nullable: false),
                    ActivityTypes = table.Column<string>(type: "TEXT", nullable: false),
                    RestDays = table.Column<string>(type: "TEXT", nullable: false),
                    MinutesPerDay = table.Column<int>(type: "INTEGER", nullable: true),
                    KilometersPerDay = table.Column<float>(type: "REAL", nullable: true),
                    MetersElevationPerDay = table.Column<int>(type: "INTEGER", nullable: true),
                    CaloriesPerDay = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChallengeGoals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChallengeGoals_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ChallengeGoals_Challenges_ChallengeId",
                        column: x => x.ChallengeId,
                        principalTable: "Challenges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChallengeGoals_AthleteId",
                table: "ChallengeGoals",
                column: "AthleteId");

            migrationBuilder.CreateIndex(
                name: "IX_ChallengeGoals_ChallengeId_AthleteId",
                table: "ChallengeGoals",
                columns: new[] { "ChallengeId", "AthleteId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChallengeGoals");

            migrationBuilder.DropColumn(
                name: "GoalMeasurements",
                table: "ChallengeTemplates");

            migrationBuilder.DropColumn(
                name: "GoalMeasurements",
                table: "Challenges");
        }
    }
}
