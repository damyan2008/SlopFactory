using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Meth.Data;
using Meth.Identity;
using Meth.Models;
using Meth.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Meth.Tests
{
    public class StudentAccessTests(SqlServerDatabaseFixture fixture) : IClassFixture<SqlServerDatabaseFixture>
    {
        private const string Root = "/__authorization-tests";

        [Fact]
        public async Task Direct_profile_and_attempt_requests_obey_the_actor_resource_matrix()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            var cases = new[]
            {
                (Actor: (Guid?)null, Profile: HttpStatusCode.Unauthorized, Active: HttpStatusCode.Unauthorized, Final: HttpStatusCode.Unauthorized),
                (Actor: (Guid?)data.StudentA, Profile: HttpStatusCode.OK, Active: HttpStatusCode.OK, Final: HttpStatusCode.OK),
                (Actor: (Guid?)data.StudentB, Profile: HttpStatusCode.NotFound, Active: HttpStatusCode.NotFound, Final: HttpStatusCode.NotFound),
                (Actor: (Guid?)data.TeacherA, Profile: HttpStatusCode.OK, Active: HttpStatusCode.NotFound, Final: HttpStatusCode.OK),
                (Actor: (Guid?)data.TeacherB, Profile: HttpStatusCode.NotFound, Active: HttpStatusCode.NotFound, Final: HttpStatusCode.NotFound),
                (Actor: (Guid?)data.Admin, Profile: HttpStatusCode.OK, Active: HttpStatusCode.NotFound, Final: HttpStatusCode.OK),
                (Actor: (Guid?)data.Parent, Profile: HttpStatusCode.NotFound, Active: HttpStatusCode.NotFound, Final: HttpStatusCode.NotFound)
            };
            foreach (var item in cases)
            {
                SetActor(client, item.Actor);
                using var profile = await client.GetAsync($"{Root}/profiles/{data.StudentA}");
                using var active = await client.GetAsync($"{Root}/attempts/{data.ActiveA}");
                using var final = await client.GetAsync($"{Root}/attempts/{data.FinalA}");
                Assert.Equal(item.Profile, profile.StatusCode);
                Assert.Equal(item.Active, active.StatusCode);
                Assert.Equal(item.Final, final.StatusCode);
            }
            SetActor(client, data.StudentA);
            using var missing = await client.GetAsync($"{Root}/attempts/{Guid.NewGuid()}");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var read = await scope.ServiceProvider.GetRequiredService<AttemptService>().LoadAsync(Principal(data.TeacherA), data.FinalA);
            Assert.Equal(EntityState.Detached, db.Entry(read).State);
        }

        [Fact]
        public async Task Creation_and_posted_answer_ids_cannot_change_attempt_ownership()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            SetActor(client, data.StudentA);
            using var created = await client.PostAsJsonAsync($"{Root}/tests/{data.TestId}/attempts",
                new { studentId = data.StudentB, role = AppRoles.Admin });
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
            var result = await created.Content.ReadFromJsonAsync<CreatedAttempt>();
            Assert.Equal(data.StudentA, result!.StudentId);

            using var saved = await client.PostAsJsonAsync($"{Root}/attempts/{data.ActiveA}/answers",
                new { questionId = data.ActiveQuestionA, answer = " 7 ", studentId = data.StudentB, pointsAwarded = 20 });
            Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
            using var foreignQuestion = await client.PostAsJsonAsync($"{Root}/attempts/{data.ActiveA}/answers",
                new { questionId = data.QuestionB, answer = "7" });
            Assert.Equal(HttpStatusCode.BadRequest, foreignQuestion.StatusCode);
            using var finalized = await client.PostAsJsonAsync($"{Root}/attempts/{data.FinalA}/answers",
                new { questionId = data.FinalQuestionA, answer = "8" });
            Assert.Equal(HttpStatusCode.NotFound, finalized.StatusCode);

            foreach (var actor in new[] { data.StudentB, data.TeacherA, data.Admin, data.Parent })
            {
                SetActor(client, actor);
                using var denied = await client.PostAsJsonAsync($"{Root}/attempts/{data.ActiveA}/answers",
                    new { questionId = data.ActiveQuestionA, answer = "999" });
                Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
            }
            SetActor(client, data.TeacherA);
            using var nonStudent = await client.PostAsJsonAsync($"{Root}/tests/{data.TestId}/attempts", new { });
            Assert.Equal(HttpStatusCode.Forbidden, nonStudent.StatusCode);
            await using var db = fixture.CreateContext();
            var answer = await db.AttemptAnswers.SingleAsync(answer => answer.AttemptQuestionId == data.ActiveQuestionA);
            Assert.Equal("7", answer.SubmittedAnswer);
            Assert.Null(answer.PointsAwarded);
        }

        [Fact]
        public async Task Directory_counts_and_old_links_follow_current_class_assignments()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            SetActor(client, data.TeacherA);
            var directory = await client.GetFromJsonAsync<DirectoryResult>($"{Root}/students");
            Assert.Equal(new[] { data.StudentA }, directory!.Students);
            Assert.Equal(1, directory.Count);

            await using var scope = app.Services.CreateAsyncScope();
            var assignments = scope.ServiceProvider.GetRequiredService<ClassAssignmentService>();
            var admin = Principal(data.Admin);
            await assignments.SetTeacherAsync(admin, data.ClassB, data.TeacherA, true);
            await assignments.SetStudentAsync(admin, data.ClassB, data.StudentA, true);
            await assignments.SetTeacherAsync(admin, data.ClassA, data.TeacherA, false);
            using var stillVisible = await client.GetAsync($"{Root}/attempts/{data.FinalA}");
            Assert.Equal(HttpStatusCode.OK, stillVisible.StatusCode);
            directory = await client.GetFromJsonAsync<DirectoryResult>($"{Root}/students");
            Assert.Equal(2, directory!.Count);
            Assert.Equal(2, directory.Students.Distinct().Count());

            await assignments.SetStudentAsync(admin, data.ClassB, data.StudentA, false);
            using var revoked = await client.GetAsync($"{Root}/attempts/{data.FinalA}");
            Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
            using var profile = await client.GetAsync($"{Root}/profiles/{data.StudentA}");
            Assert.Equal(HttpStatusCode.NotFound, profile.StatusCode);
            directory = await client.GetFromJsonAsync<DirectoryResult>($"{Root}/students");
            Assert.Equal(new[] { data.StudentB }, directory!.Students);
            Assert.Equal(1, directory.Count);
            await assignments.DeleteAsync(admin, data.ClassB);
            directory = await client.GetFromJsonAsync<DirectoryResult>($"{Root}/students");
            Assert.Empty(directory!.Students);
        }

        [Fact]
        public async Task Revoked_roles_override_stale_or_forged_role_claims()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            SetActor(client, data.StudentB);
            client.DefaultRequestHeaders.Add("X-Test-Role", AppRoles.Admin);
            using var forged = await client.GetAsync($"{Root}/attempts/{data.FinalA}");
            Assert.Equal(HttpStatusCode.NotFound, forged.StatusCode);
            using var forgedDirectory = await client.GetAsync($"{Root}/students");
            Assert.Equal(HttpStatusCode.Forbidden, forgedDirectory.StatusCode);

            await using var scope = app.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            var teacher = await users.FindByIdAsync(data.TeacherA.ToString());
            Assert.True((await users.RemoveFromRoleAsync(teacher!, AppRoles.Teacher)).Succeeded);
            SetActor(client, data.TeacherA);
            client.DefaultRequestHeaders.Add("X-Test-Role", AppRoles.Teacher);
            using var revoked = await client.GetAsync($"{Root}/profiles/{data.StudentA}");
            Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
            using var noDirectory = await client.GetAsync($"{Root}/students");
            Assert.Equal(HttpStatusCode.Forbidden, noDirectory.StatusCode);

            var student = await users.FindByIdAsync(data.StudentA.ToString());
            Assert.True((await users.RemoveFromRoleAsync(student!, AppRoles.Student)).Succeeded);
            SetActor(client, data.StudentA);
            client.DefaultRequestHeaders.Add("X-Test-Role", AppRoles.Student);
            using var noAttempt = await client.GetAsync($"{Root}/attempts/{data.ActiveA}");
            Assert.Equal(HttpStatusCode.NotFound, noAttempt.StatusCode);
            using var noCreate = await client.PostAsJsonAsync($"{Root}/tests/{data.TestId}/attempts", new { });
            Assert.Equal(HttpStatusCode.Forbidden, noCreate.StatusCode);
        }

        [Fact]
        public async Task Only_admins_manage_assignments_and_membership_is_unique_and_role_checked()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            foreach (var actor in new[] { data.StudentA, data.TeacherA, data.Parent })
            {
                SetActor(client, actor);
                using var denied = await client.PostAsJsonAsync($"{Root}/classes/{data.ClassA}/students/{data.StudentB}",
                    new { assigned = true });
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            }
            SetActor(client, data.Admin);
            for (var retry = 0; retry < 2; retry++)
            {
                using var assigned = await client.PostAsJsonAsync($"{Root}/classes/{data.ClassA}/students/{data.StudentA}",
                    new { assigned = true });
                Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
            }
            using var wrongRole = await client.PostAsJsonAsync($"{Root}/classes/{data.ClassA}/students/{data.TeacherA}",
                new { assigned = true });
            Assert.Equal(HttpStatusCode.BadRequest, wrongRole.StatusCode);
            await using var db = fixture.CreateContext();
            Assert.Equal(1, await db.StudentClasses.CountAsync(row => row.ClassId == data.ClassA && row.StudentId == data.StudentA));
            db.StudentClasses.Add(new StudentClass { ClassId = data.ClassA, StudentId = data.StudentA });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        [Fact]
        public async Task Teacher_with_Student_role_can_edit_own_attempt_but_cannot_edit_an_assigned_students_attempt()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            await using var scope = app.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var teacher = await users.FindByIdAsync(data.TeacherA.ToString());
            Assert.True((await users.AddToRoleAsync(teacher!, AppRoles.Student)).Succeeded);
            SetActor(client, data.TeacherA);
            using var created = await client.PostAsJsonAsync($"{Root}/tests/{data.TestId}/attempts", new { });
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
            var attempt = await created.Content.ReadFromJsonAsync<CreatedAttempt>();
            Assert.Equal(data.TeacherA, attempt!.StudentId);
            await using var db = fixture.CreateContext();
            var ownQuestion = await db.AttemptQuestions.SingleAsync(question => question.AttemptId == attempt.Id);
            using var own = await client.PostAsJsonAsync($"{Root}/attempts/{attempt.Id}/answers",
                new { questionId = ownQuestion.Id, answer = "7" });
            Assert.Equal(HttpStatusCode.NoContent, own.StatusCode);
            using var other = await client.PostAsJsonAsync($"{Root}/attempts/{data.ActiveA}/answers",
                new { questionId = data.ActiveQuestionA, answer = "7" });
            Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        }

        [Fact]
        public async Task Revoked_admin_role_cannot_change_assignments_with_an_old_admin_claim()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            await using var scope = app.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await users.FindByIdAsync(data.Admin.ToString());
            Assert.True((await users.RemoveFromRoleAsync(admin!, AppRoles.Admin)).Succeeded);
            SetActor(client, data.Admin);
            client.DefaultRequestHeaders.Add("X-Test-Role", AppRoles.Admin);
            using var denied = await client.PostAsJsonAsync($"{Root}/classes/{data.ClassA}/students/{data.StudentB}",
                new { assigned = true });
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            await using var db = fixture.CreateContext();
            Assert.False(await db.StudentClasses.AnyAsync(row => row.ClassId == data.ClassA && row.StudentId == data.StudentB));
        }

        [Fact]
        public async Task Account_management_ignores_another_students_posted_id()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            SetActor(client, data.StudentA);
            var page = await client.GetStringAsync($"/Identity/Account/Manage/Index?userId={data.StudentB}");
            Assert.Contains(data.EmailA, page);
            Assert.DoesNotContain(data.EmailB, page);
            var token = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
            Assert.True(token.Success);
            using var posted = await client.PostAsync("/Identity/Account/Manage/Index", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Input.PhoneNumber"] = "+359888123456",
                    ["UserId"] = data.StudentB.ToString(),
                    ["Input.UserId"] = data.StudentB.ToString(),
                    ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
                }));
            Assert.Equal(HttpStatusCode.Redirect, posted.StatusCode);
            await using var db = fixture.CreateContext();
            Assert.Equal("+359888123456", (await db.Users.FindAsync(data.StudentA))!.PhoneNumber);
            Assert.Null((await db.Users.FindAsync(data.StudentB))!.PhoneNumber);
        }

        [Fact]
        public async Task Deleted_students_history_is_retained_and_admin_review_does_not_depend_on_the_deleted_owner()
        {
            using var app = AuthorizationTestHost.Create(fixture.ConnectionString);
            using var client = Client(app);
            var data = await SeedAsync(app);
            await using (var db = fixture.CreateContext())
            {
                db.Users.Remove((await db.Users.FindAsync(data.StudentA))!);
                await db.SaveChangesAsync();
            }
            SetActor(client, data.TeacherA);
            using var teacher = await client.GetAsync($"{Root}/attempts/{data.FinalA}");
            Assert.Equal(HttpStatusCode.NotFound, teacher.StatusCode);
            SetActor(client, data.StudentA);
            using var deletedOwner = await client.GetAsync($"{Root}/attempts/{data.FinalA}");
            Assert.Equal(HttpStatusCode.NotFound, deletedOwner.StatusCode);
            SetActor(client, data.Admin);
            using var admin = await client.GetAsync($"{Root}/attempts/{data.FinalA}");
            Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
        }

        private static HttpClient Client(WebApplicationFactory<Program> app) =>
            app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        private static void SetActor(HttpClient client, Guid? actor)
        {
            client.DefaultRequestHeaders.Remove("X-Test-Actor");
            client.DefaultRequestHeaders.Remove("X-Test-Role");
            if (actor.HasValue)
            {
                client.DefaultRequestHeaders.Add("X-Test-Actor", actor.Value.ToString());
            }
        }

        private static ClaimsPrincipal Principal(Guid id) =>
            new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()) }, "Test"));

        private static async Task<Scenario> SeedAsync(WebApplicationFactory<Program> app)
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            var studentA = await CreateUserAsync(AppRoles.Student);
            var studentB = await CreateUserAsync(AppRoles.Student);
            var teacherA = await CreateUserAsync(AppRoles.Teacher);
            var teacherB = await CreateUserAsync(AppRoles.Teacher);
            var admin = await CreateUserAsync(AppRoles.Admin);
            var parent = await CreateUserAsync(AppRoles.Parent);
            var assignments = scope.ServiceProvider.GetRequiredService<ClassAssignmentService>();
            var actor = Principal(admin.Id);
            var classA = await assignments.CreateAsync(actor, "Class A");
            var classB = await assignments.CreateAsync(actor, "Class B");
            await assignments.SetTeacherAsync(actor, classA.Id, teacherA.Id, true);
            await assignments.SetTeacherAsync(actor, classB.Id, teacherB.Id, true);
            await assignments.SetStudentAsync(actor, classA.Id, studentA.Id, true);
            await assignments.SetStudentAsync(actor, classB.Id, studentB.Id, true);
            var test = new Test { Title = "Authorization test", IsPublished = true };
            test.Questions.Add(new TestQuestion
            {
                Position = 1,
                Question = new Question
                {
                    Topic = new Topic { Name = "Authorization topic " + Guid.NewGuid() },
                    Type = QuestionType.Numeric,
                    Text = "What is 7?",
                    AnswerConfig = """{"values":["7"]}""",
                    Solution = """["The answer is 7."]"""
                }
            });
            db.Tests.Add(test);
            await db.SaveChangesAsync();
            var activeA = TestAttempt.Create(studentA.Id, test, DateTime.UtcNow);
            var finalA = TestAttempt.Create(studentA.Id, test, DateTime.UtcNow);
            var activeB = TestAttempt.Create(studentB.Id, test, DateTime.UtcNow);
            db.TestAttempts.AddRange(activeA, finalA, activeB);
            await db.SaveChangesAsync();
            // Attempts are created Active; finalizing is a separate save.
            finalA.FinalizeAttempt(finalA.Questions.ToDictionary(question => question.Id, _ => 0), DateTime.UtcNow);
            await db.SaveChangesAsync();
            return new Scenario(studentA.Id, studentB.Id, teacherA.Id, teacherB.Id, admin.Id, parent.Id,
                classA.Id, classB.Id, test.Id, activeA.Id, activeA.Questions.Single().Id, finalA.Id,
                finalA.Questions.Single().Id, activeB.Questions.Single().Id, studentA.Email!, studentB.Email!);

            async Task<ApplicationUser> CreateUserAsync(string role)
            {
                var email = $"access-{Guid.NewGuid():N}@example.test";
                var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                Assert.True((await users.CreateAsync(user)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
                return user;
            }
        }

        private record Scenario(Guid StudentA, Guid StudentB, Guid TeacherA, Guid TeacherB, Guid Admin, Guid Parent,
            Guid ClassA, Guid ClassB, Guid TestId, Guid ActiveA, Guid ActiveQuestionA, Guid FinalA,
            Guid FinalQuestionA, Guid QuestionB, string EmailA, string EmailB);
        private record DirectoryResult(int Count, Guid[] Students);
        private record CreatedAttempt(Guid Id, Guid StudentId);
    }
}
