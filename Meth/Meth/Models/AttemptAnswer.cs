namespace Meth.Models
{
    public class AttemptAnswer
    {
        private AttemptAnswer() { }

        internal AttemptAnswer(Guid attemptQuestionId) => AttemptQuestionId = attemptQuestionId;

        public Guid AttemptQuestionId { get; private set; }
        public string? SubmittedAnswer { get; private set; }
        public int? PointsAwarded { get; private set; }

        internal void SaveDraft(string? answer, QuestionType type)
        {
            answer = answer?.Trim();
            if (answer?.Length > QuestionContract.SubmittedAnswerMaxLength)
            {
                throw new ArgumentException($"Answers must be at most {QuestionContract.SubmittedAnswerMaxLength} characters.", nameof(answer));
            }
            SubmittedAnswer = string.IsNullOrEmpty(answer) ? null : answer;
            if (type == QuestionType.SingleChoice)
            {
                SubmittedAnswer = SubmittedAnswer?.ToUpperInvariant();
            }
        }

        internal void RecordPoints(int points) => PointsAwarded = points;
    }
}
