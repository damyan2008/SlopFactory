using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Meth.Data.Migrations
{
    /// <summary>
    /// Enforces the attempt lifecycle across tables, where check constraints cannot reach:
    /// <list type="bullet">
    /// <item>Attempts are inserted Active. The only transition is Active → Finalized; Finalized is terminal.</item>
    /// <item>Finalizing requires a scored answer for every attempt question, and their sum must equal TotalPoints.</item>
    /// <item>Awarded points are 0 or the snapshot question's MaxPoints.</item>
    /// <item>Answers of a finalized attempt cannot be inserted or changed. Deletes are not guarded, so a whole attempt
    /// (and its loaded graph, which EF deletes answers-first) can still be removed.</item>
    /// </list>
    /// EF saves the answers' points before the attempt row (it orders updates by table), so the attempt trigger sees them.
    /// A stale answer save on an attempt finalized meanwhile is therefore stopped by the answer trigger.
    /// </summary>
    public partial class EnforceAttemptLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TRIGGER [dbo].[TR_TestAttempts_Lifecycle] ON [dbo].[TestAttempts] AFTER INSERT, UPDATE AS
                BEGIN
                    SET NOCOUNT ON;

                    IF NOT EXISTS (SELECT 1 FROM deleted)
                    BEGIN
                        IF EXISTS (SELECT 1 FROM inserted WHERE [State] <> N'Active')
                            THROW 51000, N'An attempt must be created in the Active state.', 1;
                        RETURN;
                    END;

                    IF EXISTS (
                        SELECT 1 FROM deleted AS d JOIN inserted AS i ON i.[Id] = d.[Id]
                        WHERE d.[State] = N'Finalized'
                          AND (i.[State] <> d.[State] OR i.[CompletedAtUtc] <> d.[CompletedAtUtc] OR i.[TotalPoints] <> d.[TotalPoints]))
                        THROW 51001, N'A finalized attempt cannot be reopened or rescored.', 1;

                    IF EXISTS (
                        SELECT 1 FROM deleted AS d JOIN inserted AS i ON i.[Id] = d.[Id]
                        CROSS APPLY (
                            SELECT COUNT(*) AS [Questions], COUNT(a.[PointsAwarded]) AS [Scored], SUM(a.[PointsAwarded]) AS [Total]
                            FROM [dbo].[AttemptQuestions] AS q
                            LEFT JOIN [dbo].[AttemptAnswers] AS a ON a.[AttemptQuestionId] = q.[Id]
                            WHERE q.[AttemptId] = i.[Id]) AS s
                        WHERE d.[State] = N'Active' AND i.[State] = N'Finalized'
                          AND (s.[Questions] <> i.[QuestionCount] OR s.[Scored] <> s.[Questions] OR s.[Total] <> i.[TotalPoints]))
                        THROW 51002, N'Finalizing requires a score for every attempt question, summing to the attempt total.', 1;
                END;
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER [dbo].[TR_AttemptAnswers_Scoring] ON [dbo].[AttemptAnswers] AFTER INSERT, UPDATE AS
                BEGIN
                    SET NOCOUNT ON;

                    IF EXISTS (
                        SELECT 1 FROM inserted AS i
                        JOIN [dbo].[AttemptQuestions] AS q ON q.[Id] = i.[AttemptQuestionId]
                        WHERE i.[PointsAwarded] NOT IN (0, q.[MaxPoints]))
                        THROW 51003, N'Awarded points must be 0 or the question''s maximum points.', 1;

                    IF EXISTS (
                        SELECT 1
                        FROM inserted AS i
                        JOIN [dbo].[AttemptQuestions] AS q ON q.[Id] = i.[AttemptQuestionId]
                        JOIN [dbo].[TestAttempts] AS t ON t.[Id] = q.[AttemptId]
                        WHERE t.[State] = N'Finalized')
                        THROW 51004, N'Answers of a finalized attempt cannot be changed.', 1;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_AttemptAnswers_Scoring];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_TestAttempts_Lifecycle];");
        }
    }
}
