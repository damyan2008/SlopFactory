using System.Data;
using Meth.Data;
using Meth.Models;
using Microsoft.EntityFrameworkCore;

namespace Meth.Services
{
    public class AttemptService(ApplicationDbContext db)
    {
        public async Task<TestAttempt> CreateAsync(
            Guid studentId, Guid testId, DateTime startedAtUtc, CancellationToken cancellationToken = default)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var test = await db.Tests.AsNoTracking()
                .Include(test => test.Questions).ThenInclude(link => link.Question).ThenInclude(question => question.Topic)
                .SingleAsync(test => test.Id == testId, cancellationToken);
            var attempt = TestAttempt.Create(studentId, test, startedAtUtc);
            db.TestAttempts.Add(attempt);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return attempt;
        }

        public Task<TestAttempt> LoadAsync(Guid attemptId, CancellationToken cancellationToken = default) =>
            db.TestAttempts.Include(attempt => attempt.Questions).ThenInclude(question => question.Answer)
                .SingleAsync(attempt => attempt.Id == attemptId, cancellationToken);
    }
}
