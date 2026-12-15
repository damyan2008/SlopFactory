using Meth.Data;
using Meth.Models;
using Meth.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Meth.Services
{
    public class TestCatalogueService(ApplicationDbContext db)
    {
        // An attempt needs at least one question, so a published test without questions is not offered.
        private IQueryable<Test> AvailableTests =>
            db.Tests.AsNoTracking().Where(test => test.IsPublished && test.Questions.Any());

        public Task<List<TestSummary>> ListAsync(CancellationToken cancellationToken = default) =>
            Summarize(AvailableTests.OrderBy(test => test.Difficulty).ThenBy(test => test.Title).ThenBy(test => test.Id))
                .ToListAsync(cancellationToken);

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
