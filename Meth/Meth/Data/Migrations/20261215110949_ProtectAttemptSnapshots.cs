using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Meth.Data.Migrations
{
    /// <summary>
    /// Makes attempt snapshots (contract §5.4) write-once in the database too, not only through EF:
    /// <list type="bullet">
    /// <item>AttemptQuestions: no copied column may change; only QuestionId, the SET NULL link to the source, may.
    /// An attempt cannot hold more questions than its QuestionCount, nor gain questions once finalized.</item>
    /// <item>TestAttempts: the copied test content and identity columns cannot change; StudentId and TestId may still
    /// be set to NULL when the account or source test is deleted.</item>
    /// </list>
    /// Text is compared as varbinary so case-only and trailing-space edits are caught despite the database collation.
    /// </summary>
    public partial class ProtectAttemptSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TRIGGER [dbo].[TR_AttemptQuestions_Snapshot] ON [dbo].[AttemptQuestions] AFTER INSERT, UPDATE AS
                BEGIN
                    SET NOCOUNT ON;

                    IF EXISTS (SELECT 1 FROM deleted)
                    BEGIN
                        IF EXISTS (
                            SELECT [Id], [AttemptId], [OriginalQuestionId], [Position], [Difficulty], [MaxPoints], [ContractVersion],
                                   CAST([Type] AS varbinary(max)), CAST([Text] AS varbinary(max)), CAST([TopicName] AS varbinary(max)),
                                   CAST([AnswerConfig] AS varbinary(max)), CAST([Hints] AS varbinary(max)), CAST([Solution] AS varbinary(max))
                            FROM deleted
                            EXCEPT
                            SELECT [Id], [AttemptId], [OriginalQuestionId], [Position], [Difficulty], [MaxPoints], [ContractVersion],
                                   CAST([Type] AS varbinary(max)), CAST([Text] AS varbinary(max)), CAST([TopicName] AS varbinary(max)),
                                   CAST([AnswerConfig] AS varbinary(max)), CAST([Hints] AS varbinary(max)), CAST([Solution] AS varbinary(max))
                            FROM inserted)
                            THROW 51010, N'Attempt question snapshots cannot be changed.', 1;
                        RETURN;
                    END;

                    IF EXISTS (
                        SELECT 1 FROM [dbo].[TestAttempts] AS t
                        WHERE t.[Id] IN (SELECT [AttemptId] FROM inserted)
                          AND (t.[State] <> N'Active'
                               OR (SELECT COUNT(*) FROM [dbo].[AttemptQuestions] AS q WHERE q.[AttemptId] = t.[Id]) > t.[QuestionCount]))
                        THROW 51011, N'Questions cannot be added to an existing attempt snapshot.', 1;
                END;
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER [dbo].[TR_TestAttempts_Snapshot] ON [dbo].[TestAttempts] AFTER UPDATE AS
                BEGIN
                    SET NOCOUNT ON;

                    IF EXISTS (
                        SELECT [Id], [StudentReference], [OriginalTestId], [Difficulty], [StartedAtUtc], [MaxPoints], [QuestionCount],
                               CAST([Title] AS varbinary(max)), CAST([Description] AS varbinary(max))
                        FROM deleted
                        EXCEPT
                        SELECT [Id], [StudentReference], [OriginalTestId], [Difficulty], [StartedAtUtc], [MaxPoints], [QuestionCount],
                               CAST([Title] AS varbinary(max)), CAST([Description] AS varbinary(max))
                        FROM inserted)
                        THROW 51012, N'Attempt test snapshots cannot be changed.', 1;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_TestAttempts_Snapshot];");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_AttemptQuestions_Snapshot];");
        }
    }
}
