using System.Text.Json;
using Meth.Data.Seeding;
using Meth.Models;
using Meth.Validation;

namespace Meth.Tests
{
    public class ExampleContentTests
    {
        private static readonly ExampleContent Content = ExampleContent.Load();

        [Fact]
        public void Ids_are_unique_and_references_exist()
        {
            var topicIds = Content.Topics.Select(topic => topic.Id).ToList();
            var questionIds = Content.Questions.Select(question => question.Id).ToList();
            var ids = topicIds.Concat(questionIds).Concat(Content.Tests.Select(test => test.Id)).ToList();

            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.DoesNotContain(Guid.Empty, ids);
            Assert.All(Content.Questions, question => Assert.Contains(question.TopicId, topicIds));
            Assert.All(Content.Tests, test =>
            {
                Assert.Equal(test.QuestionIds.Count, test.QuestionIds.Distinct().Count());
                Assert.All(test.QuestionIds, id => Assert.Contains(id, questionIds));
            });
        }

        [Fact]
        public void Tests_span_topics_and_the_dataset_covers_every_type_and_difficulty()
        {
            Assert.Equal(Enum.GetValues<QuestionType>(), Content.Questions.Select(question => question.Type).Distinct().Order());
            Assert.Equal(Enum.GetValues<Difficulty>(), Content.Questions.Select(question => question.Difficulty).Distinct().Order());
            Assert.Equal(Enum.GetValues<Difficulty>(), Content.Tests.Select(test => test.Difficulty).Distinct().Order());

            var topics = Content.Questions.ToDictionary(question => question.Id, question => question.TopicId);
            Assert.All(Content.Tests, test => Assert.True(test.QuestionIds.Select(id => topics[id]).Distinct().Count() > 1, test.Title));
            Assert.Equal(topics.Keys.Order(), Content.Tests.SelectMany(test => test.QuestionIds).Distinct().Order());
        }

        [Fact]
        public void Questions_follow_the_contract_and_solutions_end_with_the_answer()
        {
            Assert.All(Content.Questions, item =>
            {
                var errors = QuestionContentValidator.Validate(new Question
                {
                    Type = item.Type,
                    Text = item.Text,
                    Difficulty = item.Difficulty,
                    MaxPoints = item.MaxPoints,
                    AnswerConfig = item.AnswerConfig.GetRawText(),
                    Hints = JsonSerializer.Serialize(item.Hints),
                    Solution = JsonSerializer.Serialize(item.Solution)
                });
                Assert.True(errors.Count == 0, $"{item.Text}: {string.Join(" ", errors)}");

                var answer = item.Type switch
                {
                    QuestionType.SingleChoice => $"The correct option is {item.AnswerConfig.GetProperty("correct").GetString()}.",
                    QuestionType.Numeric => item.AnswerConfig.GetProperty("values")[0].GetString()!,
                    _ => item.AnswerConfig.GetProperty("answers")[0].GetString()!
                };
                Assert.Contains(answer, item.Solution[^1]);
            });
        }
    }
}
