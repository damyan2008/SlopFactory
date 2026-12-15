using Meth.Data;
using Meth.Grading;
using Meth.Identity;
using Meth.Models;
using Meth.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Meth.Tests
{
    /// <summary>Issue #21: attempts render and grade from their snapshot, whatever happens to the source content.</summary>
    public class AttemptSnapshotTests(SqlServerDatabaseFixture fixture) : IClassFixture<SqlServerDatabaseFixture>
    {
        private const string ChoiceConfig = """{"options":[{"key":"A","text":"$x=3$"},{"key":"B","text":"$x=4$"}],"correct":"B"}""";
        private const string NumericConfig = """{"values":["2.5"],"tolerance":"0.1"}""";
        private const string TextConfig = """{"answers":["x+1","1+x"],"caseSensitive":false}""";

        [Fact]
        public async Task Rendering_grades_and_maximum_score_survive_source_edits_and_deletion()
        {
            var (studentId, testId) = await SeedAsync();
            Guid attemptId;
            await using (var db = fixture.CreateContext())
            {
                var attempt = TestAttempt.Create(studentId, await LoadTestAsync(db, testId), DateTime.UtcNow);
                db.TestAttempts.Add(attempt);
                await db.SaveChangesAsync();
                attempt.SaveAnswer(QuestionAt(attempt, 1).Id, "b");
                attempt.SaveAnswer(QuestionAt(attempt, 2).Id, "2.6");
                attempt.SaveAnswer(QuestionAt(attempt, 3).Id, "X + 1");
                await db.SaveChangesAsync();
                attemptId = attempt.Id;
            }

            List<string> renderedBefore;
            IReadOnlyDictionary<Guid, GradeResult> gradesBefore;
            await using (var db = fixture.CreateContext())
            {
                var attempt = await LoadAttemptAsync(db, attemptId);
                renderedBefore = Render(attempt);
                gradesBefore = attempt.GradeSavedAnswers();
            }
            Assert.All(gradesBefore.Values, grade => Assert.Equal(AnswerOutcome.Correct, grade.Outcome));
            Assert.Equal(6, gradesBefore.Values.Sum(grade => grade.Points));

            // Edit every part of the source: wording, options, answer keys, grading rules, points, guidance, topic, title.
            await using (var db = fixture.CreateContext())
            {
                var test = await LoadTestAsync(db, testId);
                test.Title = "Edited title";
                var choice = QuestionAt(test, 1);
                choice.Text = "Edited: solve $2x=6$.";
                choice.AnswerConfig = """{"options":[{"key":"A","text":"$x=3$"},{"key":"B","text":"$x=5$"}],"correct":"A"}""";
                var numeric = QuestionAt(test, 2);
                numeric.AnswerConfig = """{"values":["2.5"],"tolerance":"0"}""";
                numeric.MaxPoints = 20;
                var text = QuestionAt(test, 3);
                text.AnswerConfig = """{"answers":["x+1"],"caseSensitive":true}""";
                foreach (var question in test.Questions.Select(link => link.Question))
                {
                    question.Hints = """["Edited hint."]""";
                    question.Solution = """["Edited solution."]""";
                    question.Topic.Name = "Edited " + Guid.NewGuid();
                }
                await db.SaveChangesAsync();

                // The same saved answers would now be graded differently against the live questions.
                Assert.Equal(AnswerOutcome.Incorrect, Grade(choice, "b").Outcome);
                Assert.Equal(AnswerOutcome.Incorrect, Grade(numeric, "2.6").Outcome);
                Assert.Equal(AnswerOutcome.Incorrect, Grade(text, "X + 1").Outcome);
            }

            await using (var db = fixture.CreateContext())
            {
                var attempt = await LoadAttemptAsync(db, attemptId);
                Assert.Equal(renderedBefore, Render(attempt));
                Assert.Equal(gradesBefore, attempt.GradeSavedAnswers());
                Assert.Equal(("Snapshot test", 6), (attempt.Title, attempt.MaxPoints));

                var active = AttemptQuestionViewModel.ForAttempt(attempt);
                Assert.All(active, question =>
                {
                    Assert.Null(question.CorrectAnswer);
                    Assert.Null(question.Info.Hints);
                    Assert.Null(question.Info.Solution);
                });
                Assert.Equal(["A: $x=3$", "B: $x=4$"], active[0].Options.Select(option => $"{option.Key}: {option.Text}"));

                attempt.FinalizeAttempt(attempt.GradeSavedAnswers().ToDictionary(grade => grade.Key, grade => grade.Value.Points), DateTime.UtcNow);
                await db.SaveChangesAsync();
            }

            await using (var db = fixture.CreateContext())
            {
                var test = await LoadTestAsync(db, testId);
                db.Tests.Remove(test);
                db.Questions.RemoveRange(test.Questions.Select(link => link.Question));
                await db.SaveChangesAsync();
            }

            await using var reloaded = fixture.CreateContext();
            var finalized = await LoadAttemptAsync(reloaded, attemptId);
            Assert.Equal((6, 6), (finalized.TotalPoints!.Value, finalized.MaxPoints));
            Assert.Equal(renderedBefore, Render(finalized));
            Assert.Equal(gradesBefore, finalized.GradeSavedAnswers());
            var review = AttemptQuestionViewModel.ForAttempt(finalized);
            Assert.Equal(["B", "2.5", "x+1"], review.Select(question => question.CorrectAnswer));
            Assert.Equal([1, 3, 2], review.Select(question => question.PointsAwarded!.Value));
            Assert.All(review, question =>
            {
                Assert.Equal(["Original hint."], question.Info.Hints!);
                Assert.Equal(["Original solution."], question.Info.Solution!);
                Assert.StartsWith("Original topic", question.Info.TopicName);
            });
        }

        [Fact]
        public async Task Database_rejects_changes_to_question_snapshots()
        {
            var (studentId, testId) = await SeedAsync();
            var attemptId = await CreateAttemptAsync(studentId, testId);
            await using var raw = fixture.CreateContext();
            foreach (var change in new[]
            {
                "Text = UPPER(Text)",                       // case-only: the collation alone would call this equal
                "Hints = Hints + N' '",                     // trailing space
                "AnswerConfig = N'{{\"values\":[\"99\"]}}'",   // braces escaped for ExecuteSqlRaw's format string
                "MaxPoints = 20",
                "Position = Position + 10",
                "TopicName = N'Changed'",
                "ContractVersion = 2",
            })
            {
                await SqlAssert.RejectedAsync(() => raw.Database.ExecuteSqlRawAsync(
                    $"UPDATE AttemptQuestions SET {change} WHERE AttemptId = {{0}}", attemptId), 51010);
            }

            // Unlinking from a deleted source question is still allowed.
            Assert.Equal(3, await raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE AttemptQuestions SET QuestionId = NULL WHERE AttemptId = {attemptId}"));

            await SqlAssert.RejectedAsync(() => raw.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO AttemptQuestions (Id, AttemptId, QuestionId, OriginalQuestionId, Position, Type, Text, TopicName,
                    Difficulty, MaxPoints, AnswerConfig, Hints, Solution, ContractVersion)
                SELECT NEWID(), AttemptId, NULL, NEWID(), 99, Type, Text, TopicName, Difficulty, MaxPoints, AnswerConfig, Hints, Solution, ContractVersion
                FROM AttemptQuestions WHERE AttemptId = {attemptId} AND Position = 1
                """), 51011);
        }

        [Fact]
        public async Task Database_rejects_changes_to_test_snapshots_but_allows_unlinking()
        {
            var (studentId, testId) = await SeedAsync();
            var attemptId = await CreateAttemptAsync(studentId, testId);
            await using var raw = fixture.CreateContext();
            foreach (var change in new[]
            {
                "Title = LOWER(Title)",
                "Description = N'Changed'",
                "MaxPoints = MaxPoints + 1",
                "QuestionCount = QuestionCount - 1",
                "StartedAtUtc = DATEADD(day, -1, StartedAtUtc)",
                "OriginalTestId = NEWID()",
            })
            {
                await SqlAssert.RejectedAsync(() => raw.Database.ExecuteSqlRawAsync(
                    $"UPDATE TestAttempts SET {change} WHERE Id = {{0}}", attemptId), 51012);
            }
            Assert.Equal(1, await raw.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE TestAttempts SET TestId = NULL, StudentId = NULL WHERE Id = {attemptId}"));
        }

        [Fact]
        public async Task Answer_saving_through_EF_cannot_modify_snapshot_content()
        {
            var (studentId, testId) = await SeedAsync();
            var attemptId = await CreateAttemptAsync(studentId, testId);
            await using var db = fixture.CreateContext();
            var attempt = await LoadAttemptAsync(db, attemptId);
            attempt.SaveAnswer(QuestionAt(attempt, 1).Id, "A");
            db.Entry(QuestionAt(attempt, 1)).Property(question => question.Text).CurrentValue = "Tampered";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

            await using var check = fixture.CreateContext();
            var saved = await LoadAttemptAsync(check, attemptId);
            Assert.Equal("Original: solve $2x=8$.", QuestionAt(saved, 1).Text);
            Assert.Null(QuestionAt(saved, 1).Answer.SubmittedAnswer);
        }

        private static List<string> Render(TestAttempt attempt) =>
            AttemptQuestionViewModel.ForAttempt(attempt).Select(question =>
                $"{question.Position}|{question.Type}|{question.Text}|{question.MaxPoints}|" +
                string.Join(",", question.Options.Select(option => option.Key + "=" + option.Text)) + "|" +
                question.Info.TopicName + "|" + question.Info.Difficulty + "|" + question.SubmittedAnswer).ToList();

        private static GradeResult Grade(Question question, string answer) =>
            AnswerGrader.Grade(question.ContractVersion, question.Type, question.AnswerConfig, question.MaxPoints, answer);

        private static AttemptQuestion QuestionAt(TestAttempt attempt, int position) =>
            attempt.Questions.Single(question => question.Position == position);

        private static Question QuestionAt(Test test, int position) =>
            test.Questions.Single(link => link.Position == position).Question;

        private async Task<(Guid StudentId, Guid TestId)> SeedAsync()
        {
            await using var db = fixture.CreateContext();
            var student = new ApplicationUser { UserName = Guid.NewGuid().ToString() };
            var test = new Test { Title = "Snapshot test", Description = "Original instructions", IsPublished = true };
            var questions = new (QuestionType Type, string Text, int MaxPoints, string Config)[]
            {
                (QuestionType.SingleChoice, "Original: solve $2x=8$.", 1, ChoiceConfig),
                (QuestionType.Numeric, "Estimate $\\sqrt{6.25}$ to within $0.1$.", 3, NumericConfig),
                (QuestionType.ShortText, "Simplify $\\frac{x^2-1}{x-1}$.", 2, TextConfig),
            };
            for (var index = 0; index < questions.Length; index++)
            {
                var (type, text, maxPoints, config) = questions[index];
                test.Questions.Add(new TestQuestion
                {
                    Position = index + 1,
                    Question = new Question
                    {
                        Topic = new Topic { Name = "Original topic " + Guid.NewGuid() },
                        Type = type,
                        Text = text,
                        MaxPoints = maxPoints,
                        AnswerConfig = config,
                        Hints = """["Original hint."]""",
                        Solution = """["Original solution."]"""
                    }
                });
            }
            db.Users.Add(student);
            db.Tests.Add(test);
            await db.SaveChangesAsync();
            return (student.Id, test.Id);
        }

        private async Task<Guid> CreateAttemptAsync(Guid studentId, Guid testId)
        {
            await using var db = fixture.CreateContext();
            var attempt = TestAttempt.Create(studentId, await LoadTestAsync(db, testId), DateTime.UtcNow);
            db.TestAttempts.Add(attempt);
            await db.SaveChangesAsync();
            return attempt.Id;
        }

        private static Task<TestAttempt> LoadAttemptAsync(ApplicationDbContext db, Guid id) =>
            db.TestAttempts.Include(attempt => attempt.Questions).ThenInclude(question => question.Answer)
                .SingleAsync(attempt => attempt.Id == id);

        private static Task<Test> LoadTestAsync(ApplicationDbContext db, Guid testId) =>
            db.Tests.Include(test => test.Questions).ThenInclude(link => link.Question)
                .ThenInclude(question => question.Topic).SingleAsync(test => test.Id == testId);
    }
}
