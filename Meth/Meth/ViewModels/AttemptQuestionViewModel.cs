using System.Text.Json;
using Meth.Models;

namespace Meth.ViewModels
{
    public sealed record ChoiceOption(string Key, string Text);

    /// <summary>
    /// What a page renders for one attempt question. Built only from the attempt snapshot (contract §5.4), so later
    /// edits to the source test or question never change what an existing attempt shows. Content hidden in the
    /// viewing context (§7) is never copied in: during an active test only option keys and texts leave AnswerConfig.
    /// </summary>
    public sealed class AttemptQuestionViewModel
    {
        private AttemptQuestionViewModel() { }

        public Guid AttemptQuestionId { get; private init; }
        public int Position { get; private init; }
        public QuestionType Type { get; private init; }

        /// <summary>Question statement as snapshotted (plain text with TeX, contract §6).</summary>
        public string Text { get; private init; } = string.Empty;

        public int MaxPoints { get; private init; }

        /// <summary>Options in stored order for single-choice questions; empty for other types.</summary>
        public IReadOnlyList<ChoiceOption> Options { get; private init; } = [];

        public string? SubmittedAnswer { get; private init; }

        /// <summary>Stored points; null while the attempt is active.</summary>
        public int? PointsAwarded { get; private init; }

        /// <summary>
        /// The display answer (§5.2: the correct option's key, or the first listed value/answer); null when the
        /// context does not allow it.
        /// </summary>
        public string? CorrectAnswer { get; private init; }

        /// <summary>Topic, difficulty, and hints/solution when allowed.</summary>
        public QuestionInfoViewModel Info { get; private init; } = null!;

        /// <summary>
        /// Builds the questions of an attempt in order. The context comes from the attempt's stored state, never from
        /// the client: an active attempt renders as <see cref="QuestionViewContext.ActiveTest"/>, a finalized one as
        /// <see cref="QuestionViewContext.Review"/>. Questions and answers must be loaded.
        /// </summary>
        public static IReadOnlyList<AttemptQuestionViewModel> ForAttempt(TestAttempt attempt)
        {
            ArgumentNullException.ThrowIfNull(attempt);
            if (attempt.Questions.Count != attempt.QuestionCount || attempt.Questions.Any(question => question.Answer is null))
            {
                throw new InvalidOperationException("Load all attempt questions and answers before rendering the attempt.");
            }
            var context = attempt.State == AttemptState.Finalized ? QuestionViewContext.Review : QuestionViewContext.ActiveTest;
            return attempt.Questions.OrderBy(question => question.Position)
                .Select(question => From(question, context, $"attempt-{attempt.Id:N}-q{question.Position}"))
                .ToList();
        }

        private static AttemptQuestionViewModel From(AttemptQuestion question, QuestionViewContext context, string domId)
        {
            var visibility = QuestionContentVisibility.For(context);
            using var config = JsonDocument.Parse(question.AnswerConfig);
            var root = config.RootElement;

            return new AttemptQuestionViewModel
            {
                AttemptQuestionId = question.Id,
                Position = question.Position,
                Type = question.Type,
                Text = question.Text,
                MaxPoints = question.MaxPoints,
                Options = question.Type == QuestionType.SingleChoice
                    ? root.GetProperty("options").EnumerateArray()
                        .Select(option => new ChoiceOption(option.GetProperty("key").GetString()!, option.GetProperty("text").GetString()!))
                        .ToList()
                    : [],
                SubmittedAnswer = question.Answer.SubmittedAnswer,
                PointsAwarded = question.Answer.PointsAwarded,
                CorrectAnswer = visibility.CorrectAnswer ? DisplayAnswer(question.Type, root) : null,
                Info = QuestionInfoViewModel.Create(domId, question.TopicName, question.Difficulty,
                    question.Hints, question.Solution, context)
            };
        }

        private static string DisplayAnswer(QuestionType type, JsonElement config) => type switch
        {
            QuestionType.SingleChoice => config.GetProperty("correct").GetString()!,
            QuestionType.Numeric => config.GetProperty("values")[0].GetString()!,
            QuestionType.ShortText => config.GetProperty("answers")[0].GetString()!,
            _ => throw new NotSupportedException($"Question type {type} is not supported.")
        };
    }
}
