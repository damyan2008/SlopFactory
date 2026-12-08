namespace Meth.ViewModels
{
    /// <summary>
    /// What the server may include in a response for a given <see cref="QuestionViewContext"/>.
    /// This is the single place that encodes the table in docs/question-grading-contract.md §7.
    /// Content that is not visible is never put into the view model, so it never reaches the
    /// HTML; hiding with CSS is not used to enforce any of this.
    /// </summary>
    public readonly record struct QuestionContentVisibility(bool Hints, bool CorrectAnswer, bool Solution)
    {
        public static QuestionContentVisibility For(QuestionViewContext context) => context switch
        {
            QuestionViewContext.ActiveTest => new(Hints: false, CorrectAnswer: false, Solution: false),
            QuestionViewContext.Review => new(Hints: true, CorrectAnswer: true, Solution: true),
            // §7: hints "yes, on request" — they are delivered inside the collapsed
            // question-information area, which the student opens to request them.
            QuestionViewContext.PracticeBeforeSubmit => new(Hints: true, CorrectAnswer: false, Solution: false),
            QuestionViewContext.PracticeAfterSubmit => new(Hints: true, CorrectAnswer: true, Solution: true),
            QuestionViewContext.PracticeRevealed => new(Hints: true, CorrectAnswer: true, Solution: true),
            _ => throw new ArgumentOutOfRangeException(nameof(context), context, "Unknown question view context.")
        };
    }
}
