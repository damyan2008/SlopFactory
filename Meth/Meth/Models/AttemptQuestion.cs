using Meth.Grading;
using Meth.Validation;

namespace Meth.Models
{
    /// <summary>Content copied once from a live question. Rendering and grading use these values.</summary>
    public class AttemptQuestion
    {
        private AttemptQuestion() { }

        internal AttemptQuestion(Guid attemptId, TestQuestion link)
        {
            var question = link.Question;
            if (question is null || question.Id == Guid.Empty || question.Topic is null)
            {
                throw new ArgumentException("The saved question and its topic must be loaded.", nameof(link));
            }
            var errors = QuestionContentValidator.Validate(question);
            if (errors.Count > 0)
            {
                throw new QuestionContentException(errors);
            }

            AttemptId = attemptId;
            QuestionId = question.Id;
            OriginalQuestionId = question.Id;
            Position = link.Position;
            Type = question.Type;
            Text = question.Text;
            TopicName = question.Topic.Name;
            Difficulty = question.Difficulty;
            MaxPoints = question.MaxPoints;
            AnswerConfig = question.AnswerConfig;
            Hints = question.Hints;
            Solution = question.Solution;
            ContractVersion = question.ContractVersion;
            Answer = new AttemptAnswer(Id);
        }

        public Guid Id { get; private set; } = Guid.NewGuid();
        public Guid AttemptId { get; private set; }
        public Guid? QuestionId { get; private set; }
        public Guid OriginalQuestionId { get; private set; }
        public int Position { get; private set; }
        public QuestionType Type { get; private set; }
        public string Text { get; private set; } = string.Empty;
        public string TopicName { get; private set; } = string.Empty;
        public Difficulty Difficulty { get; private set; }
        public int MaxPoints { get; private set; }
        public string AnswerConfig { get; private set; } = string.Empty;
        public string Hints { get; private set; } = string.Empty;
        public string Solution { get; private set; } = string.Empty;
        public short ContractVersion { get; private set; }
        public AttemptAnswer Answer { get; private set; } = null!;

        /// <summary>Grades an answer using only this snapshot's rules (contract §5.4), never the live question.</summary>
        public GradeResult Grade(string? answer) =>
            AnswerGrader.Grade(ContractVersion, Type, AnswerConfig, MaxPoints, answer);
    }
}
