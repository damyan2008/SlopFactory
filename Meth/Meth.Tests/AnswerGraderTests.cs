using Meth.Grading;
using Meth.Models;

namespace Meth.Tests
{
    /// <summary>Representative vectors from docs/question-grading-contract.md §9.</summary>
    public class AnswerGraderTests
    {
        private const string Choice = """{"options":[{"key":"A","text":"$x=3$"},{"key":"B","text":"$x=4$"},{"key":"C","text":"$x=7$"},{"key":"D","text":"$x=14$"}],"correct":"B"}""";
        private const string Seven = """{"values":["7"],"tolerance":"0"}""";
        private const string ThreeQuarters = """{"values":["3/4"]}""";
        private const string Estimate = """{"values":["2.5"],"tolerance":"0.1"}""";
        private const string TwoRoots = """{"values":["3","-3"],"tolerance":"0"}""";
        private const string Expression = """{"answers":["x+1","1+x"],"caseSensitive":false}""";
        private const string CaseSensitive = """{"answers":["N"],"caseSensitive":true}""";

        public static TheoryData<QuestionType, string, string?, AnswerOutcome, string?> Vectors => new()
        {
            { QuestionType.SingleChoice, Choice, "B", AnswerOutcome.Correct, null },
            { QuestionType.SingleChoice, Choice, " b ", AnswerOutcome.Correct, null },
            { QuestionType.SingleChoice, Choice, "A", AnswerOutcome.Incorrect, null },
            { QuestionType.SingleChoice, Choice, null, AnswerOutcome.Unanswered, null },
            { QuestionType.SingleChoice, Choice, "   ", AnswerOutcome.Unanswered, null },
            { QuestionType.SingleChoice, Choice, "E", AnswerOutcome.Rejected, AnswerErrorCodes.ChoiceUnknown },
            { QuestionType.SingleChoice, Choice, "4", AnswerOutcome.Rejected, AnswerErrorCodes.ChoiceUnknown },
            { QuestionType.Numeric, Seven, "14 / 2", AnswerOutcome.Correct, null },
            { QuestionType.Numeric, Seven, "7,0", AnswerOutcome.Correct, null },
            { QuestionType.Numeric, Seven, " 7 ", AnswerOutcome.Correct, null },
            { QuestionType.Numeric, Seven, "−7", AnswerOutcome.Incorrect, null },
            { QuestionType.Numeric, Seven, "6.99", AnswerOutcome.Incorrect, null },
            { QuestionType.Numeric, Seven, "seven", AnswerOutcome.Rejected, AnswerErrorCodes.NumericFormat },
            { QuestionType.Numeric, Seven, "7/0", AnswerOutcome.Rejected, AnswerErrorCodes.NumericZeroDenominator },
            { QuestionType.Numeric, Seven, "7²", AnswerOutcome.Rejected, AnswerErrorCodes.NumericFormat },
            { QuestionType.Numeric, ThreeQuarters, "6/8", AnswerOutcome.Correct, null },
            { QuestionType.Numeric, ThreeQuarters, "0.7500001", AnswerOutcome.Incorrect, null },
            { QuestionType.Numeric, Estimate, "2.6", AnswerOutcome.Correct, null },
            { QuestionType.Numeric, Estimate, "13/5", AnswerOutcome.Correct, null },
            { QuestionType.Numeric, Estimate, "2.61", AnswerOutcome.Incorrect, null },
            { QuestionType.Numeric, TwoRoots, "−3", AnswerOutcome.Correct, null },
            { QuestionType.Numeric, TwoRoots, "±3", AnswerOutcome.Rejected, AnswerErrorCodes.NumericFormat },
            { QuestionType.ShortText, Expression, " X + 1 ", AnswerOutcome.Correct, null },
            { QuestionType.ShortText, Expression, "1 + X", AnswerOutcome.Correct, null },
            { QuestionType.ShortText, Expression, "(x+1)", AnswerOutcome.Incorrect, null },
            { QuestionType.ShortText, Expression, new string('x', 101), AnswerOutcome.Rejected, AnswerErrorCodes.TextTooLong },
            { QuestionType.ShortText, CaseSensitive, " N ", AnswerOutcome.Correct, null },
            { QuestionType.ShortText, CaseSensitive, "n", AnswerOutcome.Incorrect, null },
            { QuestionType.ShortText, Expression, new string('x', 201), AnswerOutcome.Rejected, AnswerErrorCodes.AnswerTooLong },
        };

        [Theory]
        [MemberData(nameof(Vectors))]
        public void Grades_contract_vectors(QuestionType type, string config, string? answer, AnswerOutcome outcome, string? errorCode)
        {
            var result = AnswerGrader.Grade(QuestionContract.CurrentVersion, type, config, 3, answer);
            Assert.Equal(new GradeResult(outcome, outcome == AnswerOutcome.Correct ? 3 : 0, errorCode), result);
        }

        [Fact]
        public void Unknown_contract_versions_fail_loudly()
        {
            Assert.Throws<NotSupportedException>(() => AnswerGrader.Grade(2, QuestionType.Numeric, Seven, 2, "7"));
        }
    }
}
