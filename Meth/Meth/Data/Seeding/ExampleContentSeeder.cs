using System.Data;
using System.Text.Encodings.Web;
using System.Text.Json;
using Meth.Models;
using Microsoft.EntityFrameworkCore;

namespace Meth.Data.Seeding
{
    internal static class ExampleContentSeeder
    {
        // Keeps characters such as "+" readable in the stored JSON.
        private static readonly JsonSerializerOptions StoredJson = new()
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static Task<string> SeedAsync(ApplicationDbContext db) => SeedAsync(db, ExampleContent.Load());

        public static async Task<string> SeedAsync(ApplicationDbContext db, ExampleContent content)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            await SaveTopicsAsync(db, content.Topics);
            await SaveQuestionsAsync(db, content.Questions);
            await SaveTestsAsync(db, content.Tests);

            await transaction.CommitAsync();
            return $"Example content is ready: {content.Topics.Count} topics, {content.Questions.Count} questions, {content.Tests.Count} tests.";
        }

        private static async Task SaveTopicsAsync(ApplicationDbContext db, IReadOnlyList<ExampleTopic> topics)
        {
            var ids = topics.Select(topic => topic.Id).ToList();
            var names = topics.Select(topic => topic.Name).ToList();
            var conflict = await db.Topics.AsNoTracking()
                .FirstOrDefaultAsync(topic => names.Contains(topic.Name) && !ids.Contains(topic.Id));
            if (conflict is not null)
            {
                throw new InvalidOperationException(
                    $"A topic named '{conflict.Name}' already exists outside the example content. Rename it before seeding.");
            }

            foreach (var item in topics)
            {
                var topic = await db.Topics.FindAsync(item.Id) ?? db.Topics.Add(new Topic { Id = item.Id }).Entity;
                topic.Name = item.Name;
            }

            await db.SaveChangesAsync();
        }

        private static async Task SaveQuestionsAsync(ApplicationDbContext db, IReadOnlyList<ExampleQuestion> questions)
        {
            foreach (var item in questions)
            {
                var question = await db.Questions.FindAsync(item.Id) ?? db.Questions.Add(new Question { Id = item.Id }).Entity;
                question.TopicId = item.TopicId;
                question.Type = item.Type;
                question.Text = item.Text;
                question.Difficulty = item.Difficulty;
                question.MaxPoints = item.MaxPoints;
                question.AnswerConfig = JsonSerializer.Serialize(item.AnswerConfig, StoredJson);
                question.Hints = JsonSerializer.Serialize(item.Hints, StoredJson);
                question.Solution = JsonSerializer.Serialize(item.Solution, StoredJson);
                question.ContractVersion = QuestionContract.CurrentVersion;
            }

            await db.SaveChangesAsync();
        }

        private static async Task SaveTestsAsync(ApplicationDbContext db, IReadOnlyList<ExampleTest> tests)
        {
            foreach (var item in tests)
            {
                var test = await db.Tests.Include(test => test.Questions).SingleOrDefaultAsync(test => test.Id == item.Id)
                    ?? db.Tests.Add(new Test { Id = item.Id }).Entity;
                test.Title = item.Title;
                test.Description = item.Description;
                test.Difficulty = item.Difficulty;
                test.IsPublished = item.IsPublished;

                // Positions are unique per test, so outdated links are deleted before new ones are added.
                var positions = item.QuestionIds.Select((id, index) => (id, position: index + 1)).ToList();
                db.TestQuestions.RemoveRange(test.Questions
                    .Where(link => !positions.Contains((link.QuestionId, link.Position))).ToList());
                await db.SaveChangesAsync();

                foreach (var (id, position) in positions.Where(expected => test.Questions.All(link => link.QuestionId != expected.id)))
                {
                    db.TestQuestions.Add(new TestQuestion { TestId = test.Id, QuestionId = id, Position = position });
                }
                await db.SaveChangesAsync();
            }
        }
    }
}
