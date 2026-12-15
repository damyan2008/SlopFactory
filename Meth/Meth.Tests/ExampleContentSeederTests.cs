using System.Text.Json;
using Meth.Data.Seeding;
using Meth.Identity;
using Meth.Models;
using Meth.Services;
using Microsoft.EntityFrameworkCore;

namespace Meth.Tests
{
    public sealed class ExampleContentSeederTests : IDisposable
    {
        // Each test needs its own empty database.
        private readonly SqlServerDatabaseFixture fixture = new();

        public void Dispose() => fixture.Dispose();

        [Fact]
        public async Task Seeding_persists_the_whole_dataset_in_order_without_accounts_or_attempts()
        {
            var content = ExampleContent.Load();

            await SeedAsync();

            await using var db = fixture.CreateContext();
            Assert.Equal(
                content.Topics.Select(topic => (topic.Id, topic.Name)).Order(),
                (await db.Topics.ToListAsync()).Select(topic => (topic.Id, topic.Name)).Order());

            var questions = await db.Questions.ToDictionaryAsync(question => question.Id);
            Assert.Equal(content.Questions.Count, questions.Count);
            Assert.Equal(Enum.GetValues<QuestionType>(), questions.Values.Select(question => question.Type).Distinct().Order());
            foreach (var expected in content.Questions)
            {
                var question = questions[expected.Id];
                Assert.Equal(
                    (expected.TopicId, expected.Type, expected.Text, expected.Difficulty, expected.MaxPoints, QuestionContract.CurrentVersion),
                    (question.TopicId, question.Type, question.Text, question.Difficulty, question.MaxPoints, question.ContractVersion));
                Assert.True(JsonElement.DeepEquals(
                    expected.AnswerConfig, JsonDocument.Parse(question.AnswerConfig).RootElement));
                Assert.Equal(expected.Hints, JsonSerializer.Deserialize<string[]>(question.Hints)!);
                Assert.Equal(expected.Solution, JsonSerializer.Deserialize<string[]>(question.Solution)!);
            }

            Assert.Equal(content.Tests.Count, await db.Tests.CountAsync());
            foreach (var expected in content.Tests)
            {
                var test = await db.Tests.SingleAsync(test => test.Id == expected.Id);
                Assert.Equal(
                    (expected.Title, expected.Description, expected.Difficulty, expected.IsPublished),
                    (test.Title, test.Description, test.Difficulty, test.IsPublished));
                await AssertOrderAsync(expected);
            }

            Assert.False(await db.Users.AnyAsync());
            Assert.False(await db.Roles.AnyAsync());
            Assert.False(await db.TestAttempts.AnyAsync());
        }

        [Fact]
        public async Task Repeated_seeding_restores_examples_and_preserves_other_content_and_attempts()
        {
            await SeedAsync();
            var example = ExampleContent.Load().Tests[0];
            var ownTest = new Test { Title = "Own test" };
            Guid attemptId;
            await using (var db = fixture.CreateContext())
            {
                var student = new ApplicationUser { UserName = "student" };
                db.Users.Add(student);
                ownTest.Questions.Add(new TestQuestion { QuestionId = example.QuestionIds[0], Position = 1 });
                db.Tests.Add(ownTest);
                await db.SaveChangesAsync();
                attemptId = (await new AttemptService(db).CreateAsync(student.Id, example.Id, DateTime.UtcNow)).Id;
            }
            await using (var db = fixture.CreateContext())
            {
                var test = await db.Tests.Include(test => test.Questions).SingleAsync(test => test.Id == example.Id);
                test.Title = "Changed";
                db.TestQuestions.RemoveRange(test.Questions);
                await db.SaveChangesAsync();
                db.TestQuestions.AddRange(example.QuestionIds.Reverse().Select((id, index) =>
                    new TestQuestion { TestId = example.Id, QuestionId = id, Position = index + 1 }));
                await db.SaveChangesAsync();
            }

            await SeedAsync();
            await SeedAsync();

            await using var reloaded = fixture.CreateContext();
            Assert.Equal(example.Title, (await reloaded.Tests.SingleAsync(test => test.Id == example.Id)).Title);
            await AssertOrderAsync(example);
            Assert.Equal(ExampleContent.Load().Questions.Count, await reloaded.Questions.CountAsync());
            Assert.Equal(1, await reloaded.TestQuestions.CountAsync(link => link.TestId == ownTest.Id));
            var attempt = await new AttemptService(reloaded).LoadAsync(attemptId);
            Assert.Equal(example.Id, attempt.TestId);
            Assert.Equal(example.QuestionIds, attempt.Questions.OrderBy(question => question.Position).Select(question => question.OriginalQuestionId));
        }

        [Fact]
        public async Task Seeding_stops_without_changes_when_another_topic_uses_an_example_name()
        {
            await using (var db = fixture.CreateContext())
            {
                db.Topics.Add(new Topic { Name = ExampleContent.Load().Topics[^1].Name });
                await db.SaveChangesAsync();
            }

            var error = await Assert.ThrowsAsync<InvalidOperationException>(SeedAsync);

            Assert.Contains("already exists", error.Message);
            await using var reloaded = fixture.CreateContext();
            Assert.Equal(1, await reloaded.Topics.CountAsync());
            Assert.False(await reloaded.Questions.AnyAsync());
        }

        private async Task SeedAsync()
        {
            await using var db = fixture.CreateContext();
            await ExampleContentSeeder.SeedAsync(db);
        }

        private async Task AssertOrderAsync(ExampleTest expected)
        {
            await using var db = fixture.CreateContext();
            var links = await db.TestQuestions.Where(link => link.TestId == expected.Id).OrderBy(link => link.Position).ToListAsync();
            Assert.Equal(expected.QuestionIds, links.Select(link => link.QuestionId));
            Assert.Equal(Enumerable.Range(1, links.Count), links.Select(link => link.Position));
        }
    }
}
