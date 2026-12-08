namespace Meth.ViewModels
{
    /// <summary>
    /// Where a question is being shown. Decides which parts of it the server may send
    /// (docs/question-grading-contract.md §7). Pages pick the context from server-side state
    /// (attempt status, practice reveal flag), never from anything the client sends.
    /// </summary>
    public enum QuestionViewContext
    {
        /// <summary>A full test that has not been submitted yet.</summary>
        ActiveTest,

        /// <summary>Review of a submitted full test.</summary>
        Review,

        /// <summary>Individual practice before the answer was submitted.</summary>
        PracticeBeforeSubmit,

        /// <summary>Individual practice after the answer was submitted.</summary>
        PracticeAfterSubmit,

        /// <summary>Individual practice after an explicit solution reveal (answer flagged assisted, #60).</summary>
        PracticeRevealed
    }
}
