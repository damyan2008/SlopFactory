using Meth.Data;
using Meth.Models;
using Meth.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Meth.Services
{
    public class TestCatalogueService(ApplicationDbContext db)
    {
        // Makes title search ignore case even when the database uses another collation.
        private const string SearchCollation = "Latin1_General_100_CI_AS";

        // An attempt needs at least one question, so a published test without questions is not offered.
        private IQueryable<Test> AvailableTests =>
            db.Tests.AsNoTracking().Where(test => test.IsPublished && test.Questions.Any());

        public async Task<IReadOnlyList<TestSummary>> ListAsync(string? search = null, CancellationToken cancellationToken = default)
        {
            var tests = AvailableTests;
            if (!string.IsNullOrWhiteSpace(search))
            {
                var title = search.Trim();
                if (title.Length > QuestionContract.TestTitleMaxLength)
                {
                    return [];
                }
                tests = tests.Where(test => EF.Functions.Collate(test.Title, SearchCollation).Contains(title));
            }

            return await Summarize(tests.OrderBy(test => test.Difficulty).ThenBy(test => test.Title).ThenBy(test => test.Id))
                .ToListAsync(cancellationToken);
        }

        public Task<TestSummary?> FindAsync(Guid testId, CancellationToken cancellationToken = default) =>
            Summarize(AvailableTests.Where(test => test.Id == testId)).SingleOrDefaultAsync(cancellationToken);

        private static IQueryable<TestSummary> Summarize(IQueryable<Test> tests) =>
            tests.Select(test => new TestSummary(
                test.Id,
                test.Title,
                test.Description,
                test.Difficulty,
                test.Questions.Count,
                test.Questions.Sum(link => link.Question.MaxPoints),
                test.Questions.OrderBy(link => link.Position).Select(link => link.Question.Topic.Name).ToList()));
    }
}
