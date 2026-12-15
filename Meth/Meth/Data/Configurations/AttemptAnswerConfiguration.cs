using Meth.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Meth.Data.Configurations
{
    public class AttemptAnswerConfiguration : IEntityTypeConfiguration<AttemptAnswer>
    {
        /// <summary>
        /// Awarded points must be 0 or the snapshot question's MaxPoints, and answers of a finalized attempt cannot be
        /// inserted or changed (SQL in migration EnforceAttemptLifecycle).
        /// </summary>
        public const string ScoringTrigger = "TR_AttemptAnswers_Scoring";

        public void Configure(EntityTypeBuilder<AttemptAnswer> builder)
        {
            // One answer per attempt question: the key is the attempt question's ID.
            builder.ToTable("AttemptAnswers", table =>
            {
                table.HasTrigger(ScoringTrigger);
                table.HasCheckConstraint("CK_AttemptAnswers_Points",
                    $"([PointsAwarded] IS NULL OR [PointsAwarded] BETWEEN 0 AND {QuestionContract.MaxMaxPoints}) AND " +
                    "([SubmittedAnswer] IS NOT NULL OR [PointsAwarded] IS NULL OR [PointsAwarded] = 0)");
                table.HasCheckConstraint("CK_AttemptAnswers_NotBlank", "[SubmittedAnswer] IS NULL OR LEN([SubmittedAnswer]) > 0");
            });
            builder.HasKey(answer => answer.AttemptQuestionId);
            builder.Property(answer => answer.SubmittedAnswer).HasMaxLength(QuestionContract.SubmittedAnswerMaxLength);
        }
    }
}
