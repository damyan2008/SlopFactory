using Meth.Grading;

namespace Meth.Models
{
    /// <summary>A student's independent test sitting, with immutable content and stored results.</summary>
    public class TestAttempt
    {
        private readonly List<AttemptQuestion> _questions = [];

        private TestAttempt() { }

        public Guid Id { get; private set; } = Guid.NewGuid();
        public Guid? StudentId { get; private set; }
        public Guid StudentReference { get; private set; }
        public Guid? TestId { get; private set; }
        public Guid OriginalTestId { get; private set; }
        public string Title { get; private set; } = string.Empty;
        public string? Description { get; private set; }
        public Difficulty Difficulty { get; private set; }
        public DateTime StartedAtUtc { get; private set; }
        public DateTime? CompletedAtUtc { get; private set; }
        public AttemptState State { get; private set; }
        public int? TotalPoints { get; private set; }
        public int MaxPoints { get; private set; }
        public int QuestionCount { get; private set; }
        public Guid Revision { get; private set; } = Guid.NewGuid();
        public IReadOnlyCollection<AttemptQuestion> Questions => _questions.AsReadOnly();

        /// <summary>Pass a saved test with its ordered questions and their topics loaded.</summary>
        public static TestAttempt Create(Guid studentId, Test test, DateTime startedAtUtc)
        {
            if (studentId == Guid.Empty)
            {
                throw new ArgumentException("A student ID is required.", nameof(studentId));
            }
            ArgumentNullException.ThrowIfNull(test);
            RequireUtc(startedAtUtc);
            if (test.Id == Guid.Empty || test.Questions.Count == 0)
            {
                throw new ArgumentException("A saved test with at least one loaded question is required.", nameof(test));
            }

            var attempt = new TestAttempt
            {
                StudentId = studentId,
                StudentReference = studentId,
                TestId = test.Id,
                OriginalTestId = test.Id,
                Title = test.Title,
                Description = test.Description,
                Difficulty = test.Difficulty,
                StartedAtUtc = startedAtUtc,
                QuestionCount = test.Questions.Count
            };
            foreach (var link in test.Questions.OrderBy(question => question.Position))
            {
                if (link.Position != attempt._questions.Count + 1 ||
                    attempt._questions.Any(question => question.OriginalQuestionId == link.QuestionId))
                {
                    throw new ArgumentException("Questions must be distinct and ordered consecutively from one.", nameof(test));
                }
                attempt._questions.Add(new AttemptQuestion(attempt.Id, link));
            }
            attempt.MaxPoints = checked(attempt._questions.Sum(question => question.MaxPoints));
            return attempt;
        }

        /// <summary>
        /// Grades every saved answer against the attempt's own snapshot, keyed by attempt question ID.
        /// Questions and answers must be loaded.
        /// </summary>
        public IReadOnlyDictionary<Guid, GradeResult> GradeSavedAnswers()
        {
            if (_questions.Count != QuestionCount || _questions.Any(question => question.Answer is null))
            {
                throw new InvalidOperationException("Load all attempt questions and answers before grading the attempt.");
            }
            return _questions.ToDictionary(question => question.Id, question => question.Grade(question.Answer.SubmittedAnswer));
        }

        public void SaveAnswer(Guid attemptQuestionId, string? answer)
        {
            RequireActiveAndLoaded();
            var question = _questions.SingleOrDefault(question => question.Id == attemptQuestionId)
                ?? throw new ArgumentException("The question does not belong to this attempt.", nameof(attemptQuestionId));
            question.Answer.SaveDraft(answer, question.Type);
            Revision = Guid.NewGuid();
        }

        /// <summary>Accepts trusted server-side grading results keyed by snapshot ID.</summary>
        public void FinalizeAttempt(IReadOnlyDictionary<Guid, int> points, DateTime completedAtUtc)
        {
            ArgumentNullException.ThrowIfNull(points);
            RequireActiveAndLoaded();
            RequireUtc(completedAtUtc);
            if (completedAtUtc < StartedAtUtc || points.Count != QuestionCount)
            {
                throw new ArgumentException("Completion time and the score for every attempt question are required.");
            }
            foreach (var question in _questions)
            {
                if (!points.TryGetValue(question.Id, out var awarded) ||
                    (awarded != 0 && awarded != question.MaxPoints) ||
                    (question.Answer.SubmittedAnswer is null && awarded != 0))
                {
                    throw new ArgumentException("Each answer must receive zero or its snapshot maximum, with zero for unanswered questions.", nameof(points));
                }
            }

            foreach (var question in _questions)
            {
                question.Answer.RecordPoints(points[question.Id]);
            }
            TotalPoints = points.Values.Sum();
            CompletedAtUtc = completedAtUtc;
            State = AttemptState.Finalized;
            Revision = Guid.NewGuid();
        }

        private void RequireActiveAndLoaded()
        {
            if (State != AttemptState.Active)
            {
                throw new InvalidOperationException("A finalized attempt cannot be changed.");
            }
            if (_questions.Count != QuestionCount || _questions.Any(question => question.Answer is null))
            {
                throw new InvalidOperationException("Load all attempt questions and answers before changing the attempt.");
            }
        }

        private static void RequireUtc(DateTime timestamp)
        {
            if (timestamp.Kind != DateTimeKind.Utc)
            {
                throw new ArgumentException("Attempt timestamps must be UTC.", nameof(timestamp));
            }
        }
    }
}
