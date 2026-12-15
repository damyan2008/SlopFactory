using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Meth.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentAttemptsAndSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TestAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    StudentReference = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    TestId = table.Column<int>(type: "int", nullable: true),
                    OriginalTestId = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Difficulty = table.Column<int>(type: "int", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TotalPoints = table.Column<int>(type: "int", nullable: true),
                    MaxPoints = table.Column<int>(type: "int", nullable: false),
                    QuestionCount = table.Column<int>(type: "int", nullable: false),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TestAttempts", x => x.Id);
                    table.CheckConstraint("CK_TestAttempts_Content", "LEN([Title]) > 0 AND LEN([StudentReference]) > 0 AND [QuestionCount] > 0 AND [MaxPoints] >= [QuestionCount] AND [Difficulty] BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_TestAttempts_State", "([State] = N'Active' AND [CompletedAtUtc] IS NULL AND [TotalPoints] IS NULL) OR ([State] = N'Finalized' AND [CompletedAtUtc] IS NOT NULL AND [CompletedAtUtc] >= [StartedAtUtc] AND [TotalPoints] IS NOT NULL AND [TotalPoints] BETWEEN 0 AND [MaxPoints])");
                    table.ForeignKey(
                        name: "FK_TestAttempts_AspNetUsers_StudentId",
                        column: x => x.StudentId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_TestAttempts_Tests_TestId",
                        column: x => x.TestId,
                        principalTable: "Tests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "AttemptQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionId = table.Column<int>(type: "int", nullable: true),
                    OriginalQuestionId = table.Column<int>(type: "int", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Text = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    TopicName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Difficulty = table.Column<int>(type: "int", nullable: false),
                    MaxPoints = table.Column<int>(type: "int", nullable: false),
                    AnswerConfig = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Hints = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Solution = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ContractVersion = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttemptQuestions", x => x.Id);
                    table.CheckConstraint("CK_AttemptQuestions_Content", "[Position] >= 1 AND [MaxPoints] BETWEEN 1 AND 20 AND [Difficulty] BETWEEN 1 AND 3 AND [ContractVersion] >= 1 AND LEN([Text]) > 0 AND LEN([TopicName]) > 0");
                    table.CheckConstraint("CK_AttemptQuestions_Json", "ISJSON([AnswerConfig]) = 1 AND LEFT(LTRIM([AnswerConfig]), 1) = N'{' AND ISJSON([Hints]) = 1 AND LEFT(LTRIM([Hints]), 1) = N'[' AND ISJSON([Solution]) = 1 AND LEFT(LTRIM([Solution]), 1) = N'['");
                    table.CheckConstraint("CK_AttemptQuestions_Type", "[Type] IN (N'SingleChoice', N'Numeric', N'ShortText')");
                    table.ForeignKey(
                        name: "FK_AttemptQuestions_Questions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "Questions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AttemptQuestions_TestAttempts_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "TestAttempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AttemptAnswers",
                columns: table => new
                {
                    AttemptQuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAnswer = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PointsAwarded = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttemptAnswers", x => x.AttemptQuestionId);
                    table.CheckConstraint("CK_AttemptAnswers_NotBlank", "[SubmittedAnswer] IS NULL OR LEN([SubmittedAnswer]) > 0");
                    table.CheckConstraint("CK_AttemptAnswers_Points", "([PointsAwarded] IS NULL OR [PointsAwarded] BETWEEN 0 AND 20) AND ([SubmittedAnswer] IS NOT NULL OR [PointsAwarded] IS NULL OR [PointsAwarded] = 0)");
                    table.ForeignKey(
                        name: "FK_AttemptAnswers_AttemptQuestions_AttemptQuestionId",
                        column: x => x.AttemptQuestionId,
                        principalTable: "AttemptQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttemptQuestions_AttemptId_OriginalQuestionId",
                table: "AttemptQuestions",
                columns: new[] { "AttemptId", "OriginalQuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttemptQuestions_AttemptId_Position",
                table: "AttemptQuestions",
                columns: new[] { "AttemptId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttemptQuestions_QuestionId",
                table: "AttemptQuestions",
                column: "QuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_TestAttempts_OriginalTestId",
                table: "TestAttempts",
                column: "OriginalTestId");

            migrationBuilder.CreateIndex(
                name: "IX_TestAttempts_StudentId_CompletedAtUtc",
                table: "TestAttempts",
                columns: new[] { "StudentId", "CompletedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_TestAttempts_TestId",
                table: "TestAttempts",
                column: "TestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttemptAnswers");

            migrationBuilder.DropTable(
                name: "AttemptQuestions");

            migrationBuilder.DropTable(
                name: "TestAttempts");
        }
    }
}
