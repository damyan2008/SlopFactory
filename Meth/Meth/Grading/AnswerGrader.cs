using System.Text;
using System.Text.Json;
using Meth.Models;

namespace Meth.Grading
{
    public enum AnswerOutcome
    {
        Unanswered,
        Incorrect,
        Correct,

        /// <summary>Malformed answer (contract §3.1 steps 3–4): nothing is graded; see <see cref="GradeResult.ErrorCode"/>.</summary>
        Rejected
    }

    /// <param name="Points">0 or the question's MaxPoints; 0 when rejected.</param>
    /// <param name="ErrorCode">One of <see cref="AnswerErrorCodes"/> when <see cref="AnswerOutcome.Rejected"/>, otherwise null.</param>
    public readonly record struct GradeResult(AnswerOutcome Outcome, int Points, string? ErrorCode = null);

    /// <summary>
    /// The pure grading function of docs/question-grading-contract.md §4.1. It reads only its arguments, which in
    /// practice come from an attempt snapshot (<see cref="AttemptQuestion"/>), never from the live question.
    /// </summary>
    public static class AnswerGrader
    {
        public static GradeResult Grade(
            short contractVersion, QuestionType type, string answerConfigJson, int maxPoints, string? submittedAnswer)
        {
            // §5.5: an unknown version must fail loudly rather than be graded by rules it was not written for.
            if (contractVersion != QuestionContract.CurrentVersion)
            {
                throw new NotSupportedException($"Grading contract version {contractVersion} is not supported.");
            }
            ArgumentOutOfRangeException.ThrowIfLessThan(maxPoints, QuestionContract.MinMaxPoints);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(maxPoints, QuestionContract.MaxMaxPoints);
            ArgumentNullException.ThrowIfNull(answerConfigJson);

            // §3.1: blank check, trim, hard length cap, type-specific parse, then grade.
            if (AnswerNormalization.IsBlank(submittedAnswer))
            {
                return new GradeResult(AnswerOutcome.Unanswered, 0);
            }
            var answer = submittedAnswer!.Trim();
            if (answer.Length > QuestionContract.SubmittedAnswerMaxLength)
            {
                return Rejected(AnswerErrorCodes.AnswerTooLong);
            }

            using var document = JsonDocument.Parse(answerConfigJson);
            var config = document.RootElement;
            bool correct;
            switch (type)
            {
                case QuestionType.SingleChoice:
                    var key = answer.Normalize(NormalizationForm.FormC).ToUpperInvariant();
                    if (!config.GetProperty("options").EnumerateArray().Any(option => option.GetProperty("key").GetString() == key))
                    {
                        return Rejected(AnswerErrorCodes.ChoiceUnknown);
                    }
                    correct = config.GetProperty("correct").GetString() == key;
                    break;

                case QuestionType.Numeric:
                    if (!NumericValue.TryParse(answer, out var value, out var errorCode))
                    {
                        return Rejected(errorCode!);
                    }
                    var tolerance = config.TryGetProperty("tolerance", out var toleranceText)
                        ? ParseKey(toleranceText.GetString())
                        : NumericValue.FromRatio(0, 1);
                    correct = config.GetProperty("values").EnumerateArray()
                        .Any(keyValue => value.IsWithin(ParseKey(keyValue.GetString()), tolerance));
                    break;

                case QuestionType.ShortText:
                    if (answer.Length > QuestionContract.ShortTextAnswerMaxLength)
                    {
                        return Rejected(AnswerErrorCodes.TextTooLong);
                    }
                    var caseSensitive = config.TryGetProperty("caseSensitive", out var flag) && flag.GetBoolean();
                    var normalized = AnswerNormalization.ShortText(answer, caseSensitive);
                    correct = config.GetProperty("answers").EnumerateArray()
                        .Any(accepted => AnswerNormalization.ShortText(accepted.GetString()!, caseSensitive) == normalized);
                    break;

                default:
                    throw new NotSupportedException($"Question type {type} is not supported.");
            }

            return correct ? new GradeResult(AnswerOutcome.Correct, maxPoints) : new GradeResult(AnswerOutcome.Incorrect, 0);
        }

        private static GradeResult Rejected(string errorCode) => new(AnswerOutcome.Rejected, 0, errorCode);

        // Snapshot content was validated when it was copied, so an unparseable key means corrupt data.
        private static NumericValue ParseKey(string? text) =>
            NumericValue.TryParse(text, out var value, out _)
                ? value
                : throw new InvalidOperationException("The answer key is not a valid number.");
    }
}
