using System.Data;
using System.Security.Claims;
using Meth.Data;
using Meth.Models;
using Microsoft.EntityFrameworkCore;

namespace Meth.Services
{
    public class AttemptService(ApplicationDbContext db, StudentAccessService access)
    {
        public async Task<TestAttempt> CreateAsync(
            ClaimsPrincipal caller, Guid testId, DateTime startedAtUtc, CancellationToken cancellationToken = default)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var studentId = await access.RequireStudentAsync(caller, cancellationToken);
            var test = await db.Tests.AsNoTracking()
                .Include(test => test.Questions).ThenInclude(link => link.Question).ThenInclude(question => question.Topic)
                .SingleOrDefaultAsync(test => test.Id == testId && test.IsPublished, cancellationToken)
                ?? throw new KeyNotFoundException("The test was not found.");
            var attempt = TestAttempt.Create(studentId, test, startedAtUtc);
            db.TestAttempts.Add(attempt);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return attempt;
        }

        /// <summary>Returns an authorized, untracked read model. Writes use owner-scoped commands.</summary>
        public async Task<TestAttempt> LoadAsync(
            ClaimsPrincipal caller, Guid attemptId, CancellationToken cancellationToken = default) =>
            await access.ReadableAttempts(caller).AsNoTracking()
                .Include(attempt => attempt.Questions).ThenInclude(question => question.Answer)
                .SingleOrDefaultAsync(attempt => attempt.Id == attemptId, cancellationToken)
                ?? throw new KeyNotFoundException("The attempt was not found.");

        public async Task SaveAnswerAsync(
            ClaimsPrincipal caller, Guid attemptId, Guid questionId, string? answer, CancellationToken cancellationToken = default)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var attempt = await access.EditableAttempts(caller)
                .Include(attempt => attempt.Questions).ThenInclude(question => question.Answer)
                .SingleOrDefaultAsync(attempt => attempt.Id == attemptId, cancellationToken)
                ?? throw new KeyNotFoundException("The attempt was not found.");
            attempt.SaveAnswer(questionId, answer);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }
}
