using Meth.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Meth.Data.Configurations
{
    public class AttemptAnswerConfiguration : IEntityTypeConfiguration<AttemptAnswer>
    {
        public void Configure(EntityTypeBuilder<AttemptAnswer> builder)
        {
            builder.ToTable("AttemptAnswers", table =>
            {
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
