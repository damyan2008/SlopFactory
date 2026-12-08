using Meth.Models;
using Meth.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Meth.Pages.Dev
{
    /// <summary>
    /// Development-only page that renders the question-information component (#49) in every
    /// viewing context with in-memory sample data, so it can be checked at desktop and mobile
    /// widths before the review (#50) and practice (#57–#60) pages exist. Returns 404 outside
    /// the Development environment.
    /// </summary>
    public class QuestionInfoPreviewModel(IWebHostEnvironment environment) : PageModel
    {
        private const string SampleHints = """
            ["Move every term to one side so the equation equals $0$.", "Try factoring: which two numbers multiply to $6$ and add to $-5$?"]
            """;

        private const string SampleSolution = """
            ["Write the equation as $x^2 - 5x + 6 = 0$.", "Factor: $(x - 2)(x - 3) = 0$.", "So $x = 2$ or $x = 3$."]
            """;

        public IReadOnlyList<(string Title, QuestionInfoViewModel Info)> Samples { get; private set; } = [];

        public IActionResult OnGet()
        {
            if (!environment.IsDevelopment())
            {
                return NotFound();
            }

            Samples =
            [
                ("Active full test (topic and difficulty only)",
                    Sample("active", Difficulty.Medium, QuestionViewContext.ActiveTest)),
                ("Practice, before submitting (hints only)",
                    Sample("practice-before", Difficulty.Easy, QuestionViewContext.PracticeBeforeSubmit)),
                ("Practice, after submitting",
                    Sample("practice-after", Difficulty.Hard, QuestionViewContext.PracticeAfterSubmit)),
                ("Submitted test review (initially expanded)",
                    Sample("review", Difficulty.Medium, QuestionViewContext.Review, initiallyExpanded: true)),
                ("Long topic name, no hints",
                    QuestionInfoViewModel.Create("long-topic",
                        "Systems of linear equations with two unknowns and parameter-dependent solutions",
                        Difficulty.Hard, "[]", SampleSolution, QuestionViewContext.Review)),
            ];

            return Page();
        }

        private static QuestionInfoViewModel Sample(string id, Difficulty difficulty, QuestionViewContext context,
            bool initiallyExpanded = false) =>
            QuestionInfoViewModel.Create(id, "Quadratic equations", difficulty, SampleHints, SampleSolution,
                context, initiallyExpanded);
    }
}
