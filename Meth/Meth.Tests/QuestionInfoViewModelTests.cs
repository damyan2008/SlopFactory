using Meth.Models;
using Meth.ViewModels;

namespace Meth.Tests
{
    /// <summary>
    /// Issue #49: the question-information model always carries topic and difficulty, and only
    /// carries hints and the worked solution when the viewing context allows them
    /// (docs/question-grading-contract.md §7). No database needed.
    /// </summary>
    public class QuestionInfoViewModelTests
    {
        private const string Hints = """["Factor the left side.", "  ", "Which numbers multiply to 6?"]""";
        private const string Solution = """["$(x-2)(x-3)=0$", "$x = 2$ or $x = 3$"]""";

        [Theory]
        [InlineData(QuestionViewContext.ActiveTest, false, false, false)]
        [InlineData(QuestionViewContext.Review, true, true, true)]
        [InlineData(QuestionViewContext.PracticeBeforeSubmit, true, false, false)]
        [InlineData(QuestionViewContext.PracticeAfterSubmit, true, true, true)]
        [InlineData(QuestionViewContext.PracticeRevealed, true, true, true)]
        public void Visibility_matches_contract_table(QuestionViewContext context, bool hints, bool answer, bool solution)
        {
            var visibility = QuestionContentVisibility.For(context);

            Assert.Equal(hints, visibility.Hints);
            Assert.Equal(answer, visibility.CorrectAnswer);
            Assert.Equal(solution, visibility.Solution);
        }

        [Fact]
        public void Unknown_context_is_rejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => QuestionContentVisibility.For((QuestionViewContext)99));
        }

        [Theory]
        [InlineData(QuestionViewContext.ActiveTest)]
        [InlineData(QuestionViewContext.Review)]
        [InlineData(QuestionViewContext.PracticeBeforeSubmit)]
        [InlineData(QuestionViewContext.PracticeAfterSubmit)]
        [InlineData(QuestionViewContext.PracticeRevealed)]
        public void Topic_and_difficulty_are_always_present(QuestionViewContext context)
        {
            var model = QuestionInfoViewModel.Create("q1", "Quadratic equations", Difficulty.Hard, Hints, Solution, context);

            Assert.Equal("Quadratic equations", model.TopicName);
            Assert.Equal(Difficulty.Hard, model.Difficulty);
            Assert.Equal("Hard", model.DifficultyLabel);
        }

        [Fact]
        public void Active_test_carries_no_hints_or_solution()
        {
            var model = QuestionInfoViewModel.Create("q1", "Fractions", Difficulty.Easy, Hints, Solution,
                QuestionViewContext.ActiveTest);

            Assert.Null(model.Hints);
            Assert.Null(model.Solution);
            Assert.False(model.HasHints);
            Assert.False(model.HasSolution);
        }

        [Fact]
        public void Hidden_content_is_not_even_parsed()
        {
            // Corrupt JSON would throw if it were parsed; in an active test it must be ignored.
            var model = QuestionInfoViewModel.Create("q1", "Fractions", Difficulty.Easy, "not json", "{",
                QuestionViewContext.ActiveTest);

            Assert.Null(model.Hints);
            Assert.Null(model.Solution);
        }

        [Fact]
        public void Practice_before_submit_has_hints_but_no_solution()
        {
            var model = QuestionInfoViewModel.Create("q1", "Fractions", Difficulty.Medium, Hints, Solution,
                QuestionViewContext.PracticeBeforeSubmit);

            Assert.Equal(new[] { "Factor the left side.", "Which numbers multiply to 6?" }, model.Hints);
            Assert.Null(model.Solution);
        }

        [Fact]
        public void Review_has_hints_and_solution_in_order()
        {
            var model = QuestionInfoViewModel.Create("q1", "Fractions", Difficulty.Medium, Hints, Solution,
                QuestionViewContext.Review);

            Assert.Equal(new[] { "Factor the left side.", "Which numbers multiply to 6?" }, model.Hints);
            Assert.Equal(new[] { "$(x-2)(x-3)=0$", "$x = 2$ or $x = 3$" }, model.Solution);
        }

        [Fact]
        public void Empty_hints_render_no_hint_section()
        {
            var model = QuestionInfoViewModel.Create("q1", "Fractions", Difficulty.Medium, "[]", Solution,
                QuestionViewContext.Review);

            Assert.NotNull(model.Hints);
            Assert.False(model.HasHints);
            Assert.True(model.HasSolution);
        }

        [Fact]
        public void Corrupt_allowed_content_fails_loudly()
        {
            Assert.Throws<InvalidOperationException>(() =>
                QuestionInfoViewModel.Create("q1", "Fractions", Difficulty.Medium, "{\"a\":1}", Solution,
                    QuestionViewContext.Review));
        }

        [Fact]
        public void Element_ids_derive_from_dom_id()
        {
            var model = QuestionInfoViewModel.Create("attempt-5-q3", "Fractions", Difficulty.Easy, "[]", Solution,
                QuestionViewContext.Review);

            Assert.Equal("attempt-5-q3-toggle", model.ToggleId);
            Assert.Equal("attempt-5-q3-panel", model.PanelId);
            Assert.False(model.InitiallyExpanded);
        }

        [Fact]
        public void FromQuestion_uses_question_fields_and_default_id()
        {
            var question = new Question
            {
                Id = Guid.Parse("00000000-0000-0000-0000-000000000042"),
                Topic = new Topic { Name = "Percentages" },
                Difficulty = Difficulty.Easy,
                Hints = Hints,
                Solution = Solution
            };

            var model = QuestionInfoViewModel.FromQuestion(question, QuestionViewContext.PracticeAfterSubmit);

            Assert.Equal($"q{question.Id}", model.DomId);
            Assert.Equal("Percentages", model.TopicName);
            Assert.Equal(Difficulty.Easy, model.Difficulty);
            Assert.True(model.HasHints);
            Assert.True(model.HasSolution);
        }

        [Fact]
        public void FromQuestion_requires_loaded_topic()
        {
            var question = new Question { Id = Guid.NewGuid(), Topic = null! };

            Assert.Throws<ArgumentException>(() =>
                QuestionInfoViewModel.FromQuestion(question, QuestionViewContext.Review));
        }

        [Theory]
        [InlineData(1, 2)]
        [InlineData(4, 4)]
        [InlineData(9, 6)]
        public void Heading_level_is_clamped(int requested, int expected)
        {
            var model = QuestionInfoViewModel.Create("q1", "Fractions", Difficulty.Easy, "[]", Solution,
                QuestionViewContext.Review);

            model.HeadingLevel = requested;

            Assert.Equal(expected, model.HeadingLevel);
        }
    }
}
