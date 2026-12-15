using Meth.Identity;
using Meth.Data;

using Meth.Models;
using Meth.Validation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Meth.Tests
{
    public class TestAttemptPersistenceTests(SqlServerDatabaseFixture fixture) : IClassFixture<SqlServerDatabaseFixture>
    {
        [Fact]
        public async Task Active_and_finalized_attempts_of_two_students_round_trip_as_separate_records()
        {
            var (studentId, testId) = await SeedAsync();
            var otherStudentId = await SeedStudentAsync();
            var finishedId = await CreateAttemptAsync(studentId, testId, finalize: true);
            var repeatedId = await CreateAttemptAsync(studentId, testId);
            var otherFinishedId = await CreateAttemptAsync(otherStudentId, testId, finalize: true, firstAnswer: "  8  ");
            Guid otherActiveId;
            await using (var db = fixture.CreateContext())
            {
                var other = await CreateSnapshotAsync(db, otherStudentId, testId);
                other.SaveAnswer(other.Questions.Single(question => question.Position == 2).Id, "  7  ");
                await db.SaveChangesAsync();
                otherActiveId = other.Id;
            }

            await using var reloaded = fixture.CreateContext();
            var finished = await LoadAttemptAsync(reloaded, finishedId);
            Assert.Equal((studentId, testId), (finished.StudentId!.Value, finished.TestId!.Value));
            Assert.Equal(AttemptState.Finalized, finished.State);
            Assert.Equal(2, finished.TotalPoints);
            Assert.Equal(5, finished.MaxPoints);
            Assert.NotNull(finished.CompletedAtUtc);
            Assert.True(finished.CompletedAtUtc >= finished.StartedAtUtc);
            Assert.Equal(2, finished.Questions.Count);
            Assert.Equal("7", finished.Questions.Single(question => question.Position == 1).Answer.SubmittedAnswer);
            var blank = finished.Questions.Single(question => question.Position == 2).Answer;
            Assert.Null(blank.SubmittedAnswer);
            Assert.Equal(0, blank.PointsAwarded);

            var otherFinished = await LoadAttemptAsync(reloaded, otherFinishedId);
            Assert.Equal(otherStudentId, otherFinished.StudentId);
            Assert.Equal(0, otherFinished.TotalPoints);
            Assert.Equal("8", otherFinished.Questions.Single(question => question.Position == 1).Answer.SubmittedAnswer);

            foreach (var (id, owner) in new[] { (repeatedId, studentId), (otherActiveId, otherStudentId) })
            {
                var active = await LoadAttemptAsync(reloaded, id);
                Assert.Equal((owner, testId), (active.StudentId!.Value, active.TestId!.Value));
                Assert.Equal(AttemptState.Active, active.State);
                Assert.Null(active.CompletedAtUtc);
                Assert.Null(active.TotalPoints);
                Assert.All(active.Questions, question => Assert.Null(question.Answer.PointsAwarded));
            }
            Assert.Equal("7", (await LoadAttemptAsync(reloaded, otherActiveId)).Questions
                .Single(question => question.Position == 2).Answer.SubmittedAnswer);

            Assert.Equal(2, await reloaded.TestAttempts.CountAsync(attempt => attempt.StudentId == studentId));
            Assert.Equal(2, await reloaded.TestAttempts.CountAsync(attempt => attempt.StudentId == otherStudentId));
            Assert.Equal(8, await reloaded.AttemptAnswers.CountAsync(answer => reloaded.AttemptQuestions
                .Where(question => question.AttemptId == finishedId || question.AttemptId == repeatedId ||
                                   question.AttemptId == otherFinishedId || question.AttemptId == otherActiveId)
                .Select(question => question.Id).Contains(answer.AttemptQuestionId)));
        }

        [Fact]
        public async Task Database_rejects_creating_finalized_reopening_and_rescoring()
        {
            var (studentId, testId) = await SeedAsync();
            await using (var db = fixture.CreateContext())
            {
                var attempt = TestAttempt.Create(studentId, await LoadTestAsync(db, testId), DateTime.UtcNow);
                attempt.FinalizeAttempt(attempt.Questions.ToDictionary(question => question.Id, _ => 0), DateTime.UtcNow);
                db.TestAttempts.Add(attempt);
                await AssertRejectedAsync(() => db.SaveChangesAsync(), 51000);
            }

            var id = await CreateAttemptAsync(studentId, testId, finalize: true);
            await using var raw = fixture.CreateContext();
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE TestAttempts SET State = N'Active', CompletedAtUtc = NULL, TotalPoints = NULL WHERE Id = {id}"), 51001);
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE TestAttempts SET TotalPoints = 0 WHERE Id = {id}"), 51001);
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE TestAttempts SET CompletedAtUtc = SYSUTCDATETIME() WHERE Id = {id}"), 51001);
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE a SET PointsAwarded = 0 FROM AttemptAnswers a JOIN AttemptQuestions q ON q.Id = a.AttemptQuestionId WHERE q.AttemptId = {id}"), 51004);
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE a SET SubmittedAnswer = N'9' FROM AttemptAnswers a JOIN AttemptQuestions q ON q.Id = a.AttemptQuestionId WHERE q.AttemptId = {id}"), 51004);

            var saved = await LoadAttemptAsync(raw, id);
            Assert.Equal((AttemptState.Finalized, 2), (saved.State, saved.TotalPoints!.Value));
            Assert.All(saved.Questions, question => Assert.NotNull(question.Answer.PointsAwarded));
        }

        [Fact]
        public async Task Database_rejects_incomplete_or_inconsistent_finalization_and_invalid_points()
        {
            var (studentId, testId) = await SeedAsync();
            var id = await CreateAttemptAsync(studentId, testId);
            await using var raw = fixture.CreateContext();
            // Answers are still unscored.
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE TestAttempts SET State = N'Finalized', CompletedAtUtc = SYSUTCDATETIME(), TotalPoints = 0 WHERE Id = {id}"), 51002);
            // Points must be 0 or the question's own maximum (question 1 is worth 2, question 2 is worth 3).
            await raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE a SET SubmittedAnswer = N'7' FROM AttemptAnswers a JOIN AttemptQuestions q ON q.Id = a.AttemptQuestionId WHERE q.AttemptId = {id}");
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE a SET PointsAwarded = 1 FROM AttemptAnswers a JOIN AttemptQuestions q ON q.Id = a.AttemptQuestionId WHERE q.AttemptId = {id}"), 51003);
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE a SET PointsAwarded = 3 FROM AttemptAnswers a JOIN AttemptQuestions q ON q.Id = a.AttemptQuestionId WHERE q.AttemptId = {id} AND q.Position = 1"), 51003);
            await raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE a SET PointsAwarded = q.MaxPoints FROM AttemptAnswers a JOIN AttemptQuestions q ON q.Id = a.AttemptQuestionId WHERE q.AttemptId = {id}");
            // The total must equal the sum of the awarded points (2 + 3).
            await AssertRejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE TestAttempts SET State = N'Finalized', CompletedAtUtc = SYSUTCDATETIME(), TotalPoints = 4 WHERE Id = {id}"), 51002);
            await raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE TestAttempts SET State = N'Finalized', CompletedAtUtc = SYSUTCDATETIME(), TotalPoints = 5 WHERE Id = {id}");
            Assert.Equal(5, (await LoadAttemptAsync(raw, id)).TotalPoints);
        }

        [Fact]
        public async Task Database_rejects_attempts_for_missing_tests_and_answers_for_missing_questions()
        {
            var (studentId, testId) = await SeedAsync();
            var id = await CreateAttemptAsync(studentId, testId);
            await using var raw = fixture.CreateContext();
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE TestAttempts SET TestId = {Guid.NewGuid()} WHERE Id = {id}"));
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => raw.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO AttemptAnswers (AttemptQuestionId) VALUES ({Guid.NewGuid()})"));
        }

        [Fact]
        public async Task Deleting_a_finalized_attempt_removes_its_questions_and_answers()
        {
            var (studentId, testId) = await SeedAsync();
            var id = await CreateAttemptAsync(studentId, testId, finalize: true);
            await using (var db = fixture.CreateContext())
            {
                db.TestAttempts.Remove(await LoadAttemptAsync(db, id));
                await db.SaveChangesAsync();
            }
            await using var check = fixture.CreateContext();
            Assert.False(await check.TestAttempts.AnyAsync(attempt => attempt.Id == id));
            Assert.False(await check.AttemptQuestions.AnyAsync(question => question.AttemptId == id));
        }

        [Fact]
        public async Task Snapshots_and_scores_survive_source_edits_and_account_test_question_deletion()
        {
            var (studentId, testId) = await SeedAsync();
            var attemptId = await CreateAttemptAsync(studentId, testId, finalize: true);
            await using (var db = fixture.CreateContext())
            {
                var source = await LoadTestAsync(db, testId);
                source.Title = "Changed title";
                foreach (var link in source.Questions)
                {
                    link.Question.Text = "Changed question";
                    link.Question.AnswerConfig = """{"values":["99"],"tolerance":"1"}""";
                    link.Question.MaxPoints = 20;
                    link.Question.Topic.Name = "Changed " + Guid.NewGuid();
                }
                await db.SaveChangesAsync();
                // Use a fresh context below so database SET NULL behavior is also tested with unloaded dependents.
            }
            await using (var db = fixture.CreateContext())
            {
                var source = await LoadTestAsync(db, testId);
                db.Tests.Remove(source);
                db.Questions.RemoveRange(source.Questions.Select(link => link.Question));
                db.Users.Remove(await db.Users.SingleAsync(user => user.Id == studentId));
                await db.SaveChangesAsync();
            }
            await using var reloaded = fixture.CreateContext();
            var historical = await LoadAttemptAsync(reloaded, attemptId);
            Assert.Null(historical.StudentId);
            Assert.Null(historical.TestId);
            Assert.Equal(studentId, historical.StudentReference);
            Assert.Equal(testId, historical.OriginalTestId);
            Assert.Equal("Original test", historical.Title);
            Assert.Equal(5, historical.MaxPoints);
            Assert.Equal(2, historical.TotalPoints);
            Assert.All(historical.Questions, question =>
            {
                Assert.Null(question.QuestionId);
                Assert.Equal("Original question", question.Text);
                Assert.Equal("""{"values":["7"],"tolerance":"0"}""", question.AnswerConfig);
                Assert.StartsWith("Original topic", question.TopicName);
                Assert.Equal("""["Try subtraction."]""", question.Hints);
                Assert.Equal("""["The answer is 7."]""", question.Solution);
                Assert.Equal(QuestionContract.CurrentVersion, question.ContractVersion);
            });
        }

        [Fact]
        public async Task Snapshot_changes_through_EF_are_rejected()
        {
            var (studentId, testId) = await SeedAsync();
            var id = await CreateAttemptAsync(studentId, testId);
            await using var db = fixture.CreateContext();
            var attempt = await LoadAttemptAsync(db, id);
            db.Entry(attempt.Questions.First()).Property(question => question.AnswerConfig).CurrentValue =
                """{"values":["999"]}""";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        [Fact]
        public async Task Invalid_lifecycle_scores_and_foreign_answers_are_rejected_before_mutating_the_attempt()
        {
            var (studentId, testId) = await SeedAsync();
            await using var db = fixture.CreateContext();
            var test = await LoadTestAsync(db, testId);
            var attempt = TestAttempt.Create(studentId, test, DateTime.UtcNow);
            db.TestAttempts.Add(attempt);
            await db.SaveChangesAsync();
            Assert.Throws<ArgumentException>(() => attempt.SaveAnswer(Guid.NewGuid(), "7"));
            Assert.Throws<ArgumentException>(() => attempt.SaveAnswer(attempt.Questions.First().Id, new string('a', 201)));
            attempt.SaveAnswer(attempt.Questions.First().Id, "7");
            var scores = attempt.Questions.ToDictionary(question => question.Id, _ => 1);
            Assert.Throws<ArgumentException>(() => attempt.FinalizeAttempt(scores, DateTime.UtcNow));
            Assert.All(attempt.Questions, question => Assert.Null(question.Answer.PointsAwarded));
            scores = attempt.Questions.ToDictionary(question => question.Id,
                question => question.Position == 1 ? question.MaxPoints : 0);
            Assert.Throws<ArgumentException>(() => attempt.FinalizeAttempt(scores, attempt.StartedAtUtc.AddSeconds(-1)));
            attempt.FinalizeAttempt(scores, DateTime.UtcNow);
            Assert.Throws<InvalidOperationException>(() => attempt.SaveAnswer(attempt.Questions.First().Id, "8"));
            Assert.Throws<InvalidOperationException>(() => attempt.FinalizeAttempt(scores, DateTime.UtcNow));
            await db.SaveChangesAsync();
        }

        [Fact]
        public async Task Concurrent_draft_save_cannot_overwrite_a_finalized_attempt()
        {
            var (studentId, testId) = await SeedAsync();
            var id = await CreateAttemptAsync(studentId, testId);
            await using var firstDb = fixture.CreateContext();
            await using var staleDb = fixture.CreateContext();
            var first = await LoadAttemptAsync(firstDb, id);
            var stale = await LoadAttemptAsync(staleDb, id);
            first.FinalizeAttempt(first.Questions.ToDictionary(question => question.Id, _ => 0), DateTime.UtcNow);
            await firstDb.SaveChangesAsync();
            stale.SaveAnswer(stale.Questions.First().Id, "7");
            // Rejected by the finalized-answer trigger or the attempt's concurrency token; either way nothing is written.
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => staleDb.SaveChangesAsync());
            await using var check = fixture.CreateContext();
            var result = await LoadAttemptAsync(check, id);
            Assert.Equal(AttemptState.Finalized, result.State);
            Assert.All(result.Questions, question => Assert.Null(question.Answer.SubmittedAnswer));
        }

        [Fact]
        public async Task Database_rejects_duplicate_answers_invalid_state_and_missing_owner()
        {
            var (studentId, testId) = await SeedAsync();
            var id = await CreateAttemptAsync(studentId, testId);
            await using var db = fixture.CreateContext();
            var attempt = await LoadAttemptAsync(db, id);
            var questionId = attempt.Questions.First().Id;
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO AttemptAnswers (AttemptQuestionId) VALUES ({questionId})"));
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE TestAttempts SET State = N'Finalized' WHERE Id = {id}"));
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE TestAttempts SET StudentId = {Guid.NewGuid()} WHERE Id = {id}"));
        }

        [Fact]
        public async Task Creation_with_a_missing_student_rolls_back_the_entire_snapshot()
        {
            var (_, testId) = await SeedAsync();
            await using (var db = fixture.CreateContext())
            {
                await Assert.ThrowsAsync<DbUpdateException>(() =>
                    CreateSnapshotAsync(db, Guid.NewGuid(), testId));
            }
            await using var check = fixture.CreateContext();
            Assert.False(await check.TestAttempts.AnyAsync(attempt => attempt.OriginalTestId == testId));
            Assert.False(await check.AttemptQuestions.AnyAsync(question =>
                check.TestAttempts.Where(attempt => attempt.OriginalTestId == testId).Select(attempt => attempt.Id).Contains(question.AttemptId)));
        }

        [Fact]
        public async Task Concurrent_finalizations_leave_one_authoritative_result()
        {
            var (studentId, testId) = await SeedAsync();
            var id = await CreateAttemptAsync(studentId, testId);
            await using var winnerDb = fixture.CreateContext();
            await using var loserDb = fixture.CreateContext();
            var winner = await LoadAttemptAsync(winnerDb, id);
            var loser = await LoadAttemptAsync(loserDb, id);
            var winnerFirst = winner.Questions.Single(question => question.Position == 1);
            winner.SaveAnswer(winnerFirst.Id, "7");
            winner.FinalizeAttempt(winner.Questions.ToDictionary(question => question.Id,
                question => question.Id == winnerFirst.Id ? question.MaxPoints : 0), DateTime.UtcNow);
            loser.FinalizeAttempt(loser.Questions.ToDictionary(question => question.Id, _ => 0), DateTime.UtcNow);
            await winnerDb.SaveChangesAsync();
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => loserDb.SaveChangesAsync());
            await using var check = fixture.CreateContext();
            var saved = await LoadAttemptAsync(check, id);
            Assert.Equal(2, saved.TotalPoints);
            Assert.Equal(2, saved.Questions.Single(question => question.Position == 1).Answer.PointsAwarded);
        }

        [Fact]
        public async Task Invalid_source_content_cannot_be_snapshotted()
        {
            var (studentId, testId) = await SeedAsync();
            await using var db = fixture.CreateContext();
            var test = await LoadTestAsync(db, testId);
            test.Questions.First().Question.AnswerConfig = "{}";
            Assert.Throws<QuestionContentException>(() => TestAttempt.Create(studentId, test, DateTime.UtcNow));
            Assert.Empty(db.ChangeTracker.Entries<TestAttempt>());
        }

        private async Task<(Guid StudentId, Guid TestId)> SeedAsync()
        {
            await using var db = fixture.CreateContext();
            var student = new ApplicationUser { UserName = Guid.NewGuid().ToString() };
            var test = new Test { Title = "Original test", Description = "Original instructions", IsPublished = true };
            for (var position = 1; position <= 2; position++)
            {
                test.Questions.Add(new TestQuestion
                {
                    Position = position,
                    Question = new Question
                    {
                        Topic = new Topic { Name = "Original topic " + Guid.NewGuid() },
                        Type = QuestionType.Numeric,
                        Text = "Original question",
                        MaxPoints = position + 1,
                        AnswerConfig = """{"values":["7"],"tolerance":"0"}""",
                        Hints = """["Try subtraction."]""",
                        Solution = """["The answer is 7."]"""
                    }
                });
            }
            db.Users.Add(student);
            db.Tests.Add(test);
            await db.SaveChangesAsync();
            return (student.Id, test.Id);
        }

        private async Task<Guid> SeedStudentAsync()
        {
            await using var db = fixture.CreateContext();
            var student = new ApplicationUser { UserName = Guid.NewGuid().ToString() };
            db.Users.Add(student);
            await db.SaveChangesAsync();
            return student.Id;
        }

        /// <summary>Saves an active attempt; with finalize, answers question 1 and finalizes it in a second save.</summary>
        private async Task<Guid> CreateAttemptAsync(Guid studentId, Guid testId, bool finalize = false, string firstAnswer = "7")
        {
            await using var db = fixture.CreateContext();
            var attempt = await CreateSnapshotAsync(db, studentId, testId);
            if (finalize)
            {
                var first = attempt.Questions.Single(question => question.Position == 1);
                attempt.SaveAnswer(first.Id, firstAnswer);
                var correct = first.Answer.SubmittedAnswer == "7";
                attempt.FinalizeAttempt(attempt.Questions.ToDictionary(question => question.Id,
                    question => question.Id == first.Id && correct ? question.MaxPoints : 0), DateTime.UtcNow);
            }
            await db.SaveChangesAsync();
            return attempt.Id;
        }

        private static async Task AssertRejectedAsync(Func<Task> action, int errorNumber)
        {
            var exception = await Record.ExceptionAsync(action);
            var sql = exception as Microsoft.Data.SqlClient.SqlException ?? exception?.InnerException as Microsoft.Data.SqlClient.SqlException;
            Assert.True(sql is not null, $"Expected SQL error {errorNumber}, got {exception?.GetType().Name ?? "no exception"}: {exception?.Message}");
            Assert.Equal(errorNumber, sql.Number);
        }

        private static Task<TestAttempt> LoadAttemptAsync(ApplicationDbContext db, Guid id) =>
            db.TestAttempts.Include(attempt => attempt.Questions).ThenInclude(question => question.Answer)
                .SingleAsync(attempt => attempt.Id == id);

        private static async Task<TestAttempt> CreateSnapshotAsync(ApplicationDbContext db, Guid studentId, Guid testId)
        {
            var attempt = TestAttempt.Create(studentId, await LoadTestAsync(db, testId), DateTime.UtcNow);
            db.TestAttempts.Add(attempt);
            await db.SaveChangesAsync();
            return attempt;
        }

        private static Task<Test> LoadTestAsync(ApplicationDbContext db, Guid testId) =>
            db.Tests.Include(test => test.Questions).ThenInclude(link => link.Question)
                .ThenInclude(question => question.Topic).SingleAsync(test => test.Id == testId);
    }
}
