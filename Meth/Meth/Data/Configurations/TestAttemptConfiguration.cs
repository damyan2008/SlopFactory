using Meth.Identity;
using Meth.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Meth.Data.Configurations
{
    public class TestAttemptConfiguration : IEntityTypeConfiguration<TestAttempt>
    {
        /// <summary>
        /// Enforces the lifecycle across tables (SQL in migration EnforceAttemptLifecycle): attempts are inserted Active;
        /// Active → Finalized requires every attempt question to have a scored answer summing to TotalPoints;
        /// Finalized is terminal (no reopening or rescoring).
        /// </summary>
        public const string LifecycleTrigger = "TR_TestAttempts_Lifecycle";

        /// <summary>
        /// The copied test content and identity columns cannot change after insert (SQL in migration
        /// ProtectAttemptSnapshots); StudentId and TestId may still be set to NULL when the source is deleted.
        /// </summary>
        public const string SnapshotTrigger = "TR_TestAttempts_Snapshot";

        public void Configure(EntityTypeBuilder<TestAttempt> builder)
        {
            builder.ToTable("TestAttempts", table =>
            {
                table.HasTrigger(LifecycleTrigger);
                table.HasTrigger(SnapshotTrigger);
                table.HasCheckConstraint("CK_TestAttempts_State",
                    "([State] = N'Active' AND [CompletedAtUtc] IS NULL AND [TotalPoints] IS NULL) OR " +
                    "([State] = N'Finalized' AND [CompletedAtUtc] IS NOT NULL AND [CompletedAtUtc] >= [StartedAtUtc] AND [TotalPoints] IS NOT NULL AND [TotalPoints] BETWEEN 0 AND [MaxPoints])");
                table.HasCheckConstraint("CK_TestAttempts_Content",
                    "LEN([Title]) > 0 AND [QuestionCount] > 0 AND [MaxPoints] >= [QuestionCount] AND [Difficulty] BETWEEN 1 AND 3");
            });
            builder.HasKey(attempt => attempt.Id);
            builder.Property(attempt => attempt.Title).HasMaxLength(QuestionContract.TestTitleMaxLength).IsRequired();
            builder.Property(attempt => attempt.Description).HasMaxLength(QuestionContract.TestDescriptionMaxLength);
            builder.Property(attempt => attempt.State).HasConversion<string>().HasMaxLength(20);
            builder.Property(attempt => attempt.Revision).IsConcurrencyToken();
            builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(attempt => attempt.StudentId).OnDelete(DeleteBehavior.SetNull);
            builder.HasOne<Test>().WithMany().HasForeignKey(attempt => attempt.TestId).OnDelete(DeleteBehavior.SetNull);
            builder.HasMany(attempt => attempt.Questions).WithOne().HasForeignKey(question => question.AttemptId).OnDelete(DeleteBehavior.Cascade);
            builder.HasIndex(attempt => new { attempt.StudentId, attempt.CompletedAtUtc });
            builder.HasIndex(attempt => attempt.OriginalTestId);

            foreach (var name in new[]
            {
                nameof(TestAttempt.StudentReference), nameof(TestAttempt.OriginalTestId),
                nameof(TestAttempt.Title), nameof(TestAttempt.Description), nameof(TestAttempt.Difficulty),
                nameof(TestAttempt.StartedAtUtc), nameof(TestAttempt.MaxPoints), nameof(TestAttempt.QuestionCount)
            })
            {
                builder.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            }
        }
    }
}
