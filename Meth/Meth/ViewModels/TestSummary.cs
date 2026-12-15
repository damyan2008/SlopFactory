using Meth.Models;

namespace Meth.ViewModels
{
    /// <summary>Test information that is safe to show before an attempt: no question text, answers, hints, or solutions.</summary>
    public sealed record TestSummary(
        Guid Id,
        string Title,
        string? Description,
        Difficulty Difficulty,
        int QuestionCount,
        int MaxPoints,
        IReadOnlyList<string> QuestionTopics)
    {
        public IEnumerable<string> Topics => QuestionTopics.Distinct();
    }
}
