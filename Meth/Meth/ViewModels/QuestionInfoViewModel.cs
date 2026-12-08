using System.Text.Json;
using Meth.Models;

namespace Meth.ViewModels
{
    /// <summary>
    /// Model for the reusable question-information disclosure (Pages/Shared/_QuestionInfo.cshtml).
    /// Topic and difficulty are always present. <see cref="Hints"/> and <see cref="Solution"/> are
    /// <c>null</c> when the viewing context does not allow them (contract §7): the JSON is not even
    /// parsed in that case, so nothing can leak into the page.
    /// </summary>
    public sealed class QuestionInfoViewModel
    {
        private QuestionInfoViewModel(string domId, string topicName, Difficulty difficulty,
            IReadOnlyList<string>? hints, IReadOnlyList<string>? solution, bool initiallyExpanded)
        {
            DomId = domId;
            TopicName = topicName;
            Difficulty = difficulty;
            Hints = hints;
            Solution = solution;
            InitiallyExpanded = initiallyExpanded;
        }

        /// <summary>Base for the element ids; unique per question on a page.</summary>
        public string DomId { get; }

        public string ToggleId => DomId + "-toggle";
        public string PanelId => DomId + "-panel";

        public string TopicName { get; }
        public Difficulty Difficulty { get; }

        /// <summary>Hints, gentlest first; <c>null</c> when not allowed, empty when the question has none.</summary>
        public IReadOnlyList<string>? Hints { get; }

        /// <summary>Worked-solution steps; <c>null</c> when not allowed.</summary>
        public IReadOnlyList<string>? Solution { get; }

        public bool InitiallyExpanded { get; }

        private int headingLevel = 3;

        /// <summary>
        /// ARIA heading level (2–6) for the "Hints" / "Worked solution" labels inside the panel,
        /// so the host page can keep its heading outline intact. Default 3.
        /// </summary>
        public int HeadingLevel
        {
            get => headingLevel;
            set => headingLevel = Math.Clamp(value, 2, 6);
        }

        public bool HasHints => Hints is { Count: > 0 };
        public bool HasSolution => Solution is { Count: > 0 };

        public string DifficultyLabel => Difficulty switch
        {
            Difficulty.Easy => "Easy",
            Difficulty.Medium => "Medium",
            Difficulty.Hard => "Hard",
            _ => Difficulty.ToString()
        };

        /// <summary>CSS modifier for the difficulty badge. The label text always carries the meaning; colour is extra.</summary>
        public string DifficultyCssModifier => Difficulty switch
        {
            Difficulty.Easy => "easy",
            Difficulty.Medium => "medium",
            Difficulty.Hard => "hard",
            _ => "unknown"
        };

        /// <summary>
        /// Builds the model from snapshot fields (contract §5.4: topic name, difficulty, hints and
        /// solution are copied into attempt/practice snapshots).
        /// </summary>
        /// <param name="domId">Unique id base, e.g. <c>"q12"</c> or <c>"attempt-5-q3"</c>.</param>
        public static QuestionInfoViewModel Create(
            string domId,
            string topicName,
            Difficulty difficulty,
            string? hintsJson,
            string? solutionJson,
            QuestionViewContext context,
            bool initiallyExpanded = false)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(domId);
            ArgumentNullException.ThrowIfNull(topicName);

            var visibility = QuestionContentVisibility.For(context);

            return new QuestionInfoViewModel(
                domId,
                topicName,
                difficulty,
                visibility.Hints ? ParseStringArray(hintsJson, "Hints") : null,
                visibility.Solution ? ParseStringArray(solutionJson, "Solution") : null,
                initiallyExpanded);
        }

        /// <summary>Builds the model from a live <see cref="Question"/> with its <see cref="Question.Topic"/> loaded.</summary>
        public static QuestionInfoViewModel FromQuestion(Question question, QuestionViewContext context,
            string? domId = null, bool initiallyExpanded = false)
        {
            ArgumentNullException.ThrowIfNull(question);
            if (question.Topic is null)
            {
                throw new ArgumentException("Question.Topic must be loaded (use Include(q => q.Topic)).", nameof(question));
            }

            return Create(domId ?? $"q{question.Id}", question.Topic.Name, question.Difficulty,
                question.Hints, question.Solution, context, initiallyExpanded);
        }

        private static IReadOnlyList<string> ParseStringArray(string? json, string field)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return Array.Empty<string>();
            }

            try
            {
                var items = JsonSerializer.Deserialize<List<string?>>(json) ?? new List<string?>();
                return items
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Select(item => item!.Trim())
                    .ToList();
            }
            catch (JsonException ex)
            {
                // Content is validated on save (QuestionContentValidator), so this means corrupt data.
                throw new InvalidOperationException($"{field} is not a JSON array of strings.", ex);
            }
        }
    }
}
