using Meth.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Meth.Data.Configurations
{
    public class AttemptQuestionConfiguration : IEntityTypeConfiguration<AttemptQuestion>
    {
        public void Configure(EntityTypeBuilder<AttemptQuestion> builder)
        {
            builder.ToTable("AttemptQuestions", table =>
            {
                table.HasCheckConstraint("CK_AttemptQuestions_Content",
                    "[Position] >= 1 AND [MaxPoints] BETWEEN 1 AND 20 AND [Difficulty] BETWEEN 1 AND 3 AND " +
                    "[ContractVersion] >= 1 AND LEN([Text]) > 0 AND LEN([TopicName]) > 0");
                table.HasCheckConstraint("CK_AttemptQuestions_Type", "[Type] IN (N'SingleChoice', N'Numeric', N'ShortText')");
                table.HasCheckConstraint("CK_AttemptQuestions_Json",
                    "ISJSON([AnswerConfig]) = 1 AND LEFT(LTRIM([AnswerConfig]), 1) = N'{' AND " +
                    "ISJSON([Hints]) = 1 AND LEFT(LTRIM([Hints]), 1) = N'[' AND " +
                    "ISJSON([Solution]) = 1 AND LEFT(LTRIM([Solution]), 1) = N'['");
            });
            builder.HasKey(question => question.Id);
            builder.Property(question => question.Type).HasConversion<string>().HasMaxLength(20);
            builder.Property(question => question.Text).HasMaxLength(QuestionContract.TextMaxLength).IsRequired();
            builder.Property(question => question.TopicName).HasMaxLength(QuestionContract.TopicNameMaxLength).IsRequired();
            builder.HasIndex(question => new { question.AttemptId, question.Position }).IsUnique();
            builder.HasIndex(question => new { question.AttemptId, question.OriginalQuestionId }).IsUnique();
            builder.HasOne<Question>().WithMany().HasForeignKey(question => question.QuestionId).OnDelete(DeleteBehavior.SetNull);
            builder.HasOne(question => question.Answer).WithOne()
                .HasForeignKey<AttemptAnswer>(answer => answer.AttemptQuestionId).OnDelete(DeleteBehavior.Cascade);
            builder.Navigation(question => question.Answer).AutoInclude();

            foreach (var property in builder.Metadata.GetProperties())
            {
                if (property.Name != nameof(AttemptQuestion.QuestionId))
                {
                    property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
                }
            }
        }
    }
}
