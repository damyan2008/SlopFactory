using System.Text.Json;
using Meth.Data;
using Meth.Data.Seeding;
using Meth.Identity;
using Meth.Models;
using Meth.Validation;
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
                attemptId = (await CreateAttemptAsync(db, student.Id, example.Id)).Id;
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
            var attempt = await LoadAttemptAsync(reloaded, attemptId);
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

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => SeedAsync());

            Assert.Contains("already exists", error.Message);
            await using var reloaded = fixture.CreateContext();
            Assert.Equal(1, await reloaded.Topics.CountAsync());
            Assert.False(await reloaded.Questions.AnyAsync());
        }

        [Fact]
        public async Task Seeding_unchanged_content_again_changes_nothing()
        {
            await SeedAsync();
            var before = await ReadContentAsync();

            await SeedAsync();

            Assert.Equal(before, await ReadContentAsync());
        }

        [Fact]
        public async Task Changed_content_is_applied_without_touching_active_or_submitted_attempts()
        {
            await SeedAsync();
            var content = ExampleContent.Load();
            var test = content.Tests[0];
            Guid activeId, submittedId;
            await using (var db = fixture.CreateContext())
            {
                var student = new ApplicationUser { UserName = "student" };
                db.Users.Add(student);
                await db.SaveChangesAsync();
                var active = await CreateAttemptAsync(db, student.Id, test.Id);
                active.SaveAnswer(active.Questions.First().Id, "A");
                var submitted = await CreateAttemptAsync(db, student.Id, test.Id);
                var answered = submitted.Questions.First();
                submitted.SaveAnswer(answered.Id, "B");
                submitted.FinalizeAttempt(
                    submitted.Questions.ToDictionary(question => question.Id, question => question == answered ? question.MaxPoints : 0),
                    DateTime.UtcNow);
                await db.SaveChangesAsync();
                (activeId, submittedId) = (active.Id, submitted.Id);
            }
            var activeBefore = await ReadAttemptAsync(activeId);
            var submittedBefore = await ReadAttemptAsync(submittedId);

            var changedId = test.QuestionIds[1];
            var changedTest = test with { Title = "New title", QuestionIds = test.QuestionIds.SkipLast(1).Reverse().ToList() };
            var changed = new ExampleContent(
                content.Topics.Select(topic => topic with { Name = "New " + topic.Name }).ToList(),
                content.Questions.Select(question => question.Id != changedId ? question : question with
                {
                    Text = "New text",
                    MaxPoints = 5,
                    AnswerConfig = JsonSerializer.SerializeToElement(new { values = new[] { "1" } })
                }).ToList(),
                content.Tests.Select(item => item.Id == test.Id ? changedTest : item).ToList());
            await SeedAsync(changed);

            await AssertOrderAsync(changedTest);
            await using (var db = fixture.CreateContext())
            {
                Assert.Equal("New title", (await db.Tests.SingleAsync(item => item.Id == test.Id)).Title);
                var question = await db.Questions.Include(item => item.Topic).SingleAsync(item => item.Id == changedId);
                Assert.Equal(("New text", 5), (question.Text, question.MaxPoints));
                Assert.StartsWith("New ", question.Topic.Name);
                Assert.Equal(content.Questions.Count, await db.Questions.CountAsync());
            }
            Assert.Equal(activeBefore, await ReadAttemptAsync(activeId));
            Assert.Equal(submittedBefore, await ReadAttemptAsync(submittedId));
        }

        [Fact]
        public async Task Seeding_completes_a_partially_populated_dataset()
        {
            await SeedAsync();
            var before = await ReadContentAsync();
            var content = ExampleContent.Load();
            await using (var db = fixture.CreateContext())
            {
                // Leaves one test without some links, one test missing, and one topic missing with its questions.
                var topicId = content.Topics[0].Id;
                db.TestQuestions.RemoveRange(await db.TestQuestions.Where(link => link.Question.TopicId == topicId).ToListAsync());
                db.Tests.Remove(await db.Tests.Include(test => test.Questions).SingleAsync(test => test.Id == content.Tests[1].Id));
                await db.SaveChangesAsync();
                db.Questions.RemoveRange(await db.Questions.Where(question => question.TopicId == topicId).ToListAsync());
                db.Topics.Remove(await db.Topics.SingleAsync(topic => topic.Id == topicId));
                await db.SaveChangesAsync();
            }
            Assert.NotEqual(before, await ReadContentAsync());

            await SeedAsync();

            Assert.Equal(before, await ReadContentAsync());
        }

        [Fact]
        public async Task Failed_seeding_saves_nothing_and_can_be_repeated()
        {
            var content = ExampleContent.Load();
            var invalid = content with
            {
                Questions = content.Questions.Select((question, index) => index == 0 ? question with { MaxPoints = 0 } : question).ToList()
            };

            await Assert.ThrowsAsync<QuestionContentException>(() => SeedAsync(invalid));

            await using (var db = fixture.CreateContext())
            {
                Assert.False(await db.Topics.AnyAsync());
            }
            await SeedAsync();
            await using var reloaded = fixture.CreateContext();
            Assert.Equal(content.Tests.Count, await reloaded.Tests.CountAsync());
        }

        [Fact]
        public async Task An_example_topic_can_take_the_previous_name_of_another_example_topic()
        {
            await SeedAsync();
            var content = ExampleContent.Load();
            var topics = content.Topics.ToList();
            topics[1] = topics[1] with { Name = topics[0].Name };
            topics[0] = topics[0] with { Name = "Renamed topic" };

            await SeedAsync(content with { Topics = topics });

            await using var db = fixture.CreateContext();
            Assert.Equal(
                topics.Select(topic => (topic.Id, topic.Name)).Order(),
                (await db.Topics.ToListAsync()).Select(topic => (topic.Id, topic.Name)).Order());
        }

        private async Task SeedAsync(ExampleContent? content = null)
        {
            await using var db = fixture.CreateContext();
            await ExampleContentSeeder.SeedAsync(db, content ?? ExampleContent.Load());
        }

        private async Task<string> ReadContentAsync()
        {
            await using var db = fixture.CreateContext();
            return JsonSerializer.Serialize(new
            {
                Topics = await db.Topics.OrderBy(topic => topic.Id)
                    .Select(topic => new { topic.Id, topic.Name }).ToListAsync(),
                Questions = await db.Questions.OrderBy(question => question.Id)
                    .Select(question => new
                    {
                        question.Id, question.TopicId, question.Type, question.Text, question.Difficulty, question.MaxPoints,
                        question.AnswerConfig, question.Hints, question.Solution, question.ContractVersion
                    }).ToListAsync(),
                Tests = await db.Tests.OrderBy(test => test.Id)
                    .Select(test => new { test.Id, test.Title, test.Description, test.Difficulty, test.IsPublished }).ToListAsync(),
                Links = await db.TestQuestions.OrderBy(link => link.TestId).ThenBy(link => link.Position)
                    .Select(link => new { link.TestId, link.QuestionId, link.Position }).ToListAsync()
            });
        }

        private static async Task<TestAttempt> CreateAttemptAsync(ApplicationDbContext db, Guid studentId, Guid testId)
        {
            var test = await db.Tests.AsNoTracking()
                .Include(test => test.Questions).ThenInclude(link => link.Question).ThenInclude(question => question.Topic)
                .SingleAsync(test => test.Id == testId);
            var attempt = TestAttempt.Create(studentId, test, DateTime.UtcNow);
            db.TestAttempts.Add(attempt);
            await db.SaveChangesAsync();
            return attempt;
        }

        private static Task<TestAttempt> LoadAttemptAsync(ApplicationDbContext db, Guid id) =>
            db.TestAttempts.Include(attempt => attempt.Questions).ThenInclude(question => question.Answer)
                .SingleAsync(attempt => attempt.Id == id);

        private async Task<string> ReadAttemptAsync(Guid id)
        {
            await using var db = fixture.CreateContext();
            var attempt = await LoadAttemptAsync(db, id);
            return JsonSerializer.Serialize(new
            {
                attempt.TestId, attempt.Title, attempt.Description, attempt.State, attempt.CompletedAtUtc,
                attempt.TotalPoints, attempt.MaxPoints, attempt.Revision,
                Questions = attempt.Questions.OrderBy(question => question.Position)
            });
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
