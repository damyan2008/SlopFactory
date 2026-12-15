using System.Security.Claims;
using System.Text.RegularExpressions;
using Meth.Data;
using Meth.Identity;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Meth.Tests
{
    public class GuidKeyMigrationTests(SqlServerDatabaseFixture fixture) : IClassFixture<SqlServerDatabaseFixture>
    {
        [Fact]
        public async Task Populated_legacy_database_preserves_credentials_relationships_claims_and_deleted_source_history()
        {
            var connectionString = new SqlConnectionStringBuilder(fixture.ConnectionString)
            {
                InitialCatalog = "Meth_GuidUpgrade_" + Guid.NewGuid().ToString("N")
            }.ConnectionString;
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString).Options;
            var hash = new PasswordHasher<ApplicationUser>().HashPassword(new ApplicationUser(), "Migration-test!7");
            await using var db = new ApplicationDbContext(options);
            try
            {
                await db.GetService<IMigrator>().MigrateAsync("20261215071105_AddStudentAttemptsAndSnapshots");
                await db.Database.OpenConnectionAsync();
                await using (var command = db.Database.GetDbConnection().CreateCommand())
                {
                    command.CommandText = LegacyData;
                    var parameter = command.CreateParameter();
                    parameter.ParameterName = "@passwordHash";
                    parameter.Value = hash;
                    command.Parameters.Add(parameter);
                    await command.ExecuteNonQueryAsync();
                }
                await db.Database.CloseConnectionAsync();
                await db.Database.MigrateAsync();

                var student = await db.Users.SingleAsync(user => user.UserName == "legacy@example.test");
                Assert.NotEqual(Guid.Empty, student.Id);
                Assert.Equal(hash, student.PasswordHash);
                Assert.Equal("legacy-security", student.SecurityStamp);
                var preservedGuid = Guid.Parse("11111111-2222-3333-4444-555555555555");
                Assert.Equal(preservedGuid, (await db.Users.SingleAsync(user => user.UserName == "guid@example.test")).Id);
                var source = await db.Tests.Include(test => test.Questions).ThenInclude(link => link.Question)
                    .ThenInclude(question => question.Topic).SingleAsync();
                Assert.NotEqual(Guid.Empty, source.Id);

                var live = await LoadAttemptAsync(db, Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"));
                Assert.Equal(student.Id, live.StudentId);
                Assert.Equal(student.Id, live.StudentReference);
                Assert.Equal(source.Id, live.TestId);
                Assert.Equal(source.Id, live.OriginalTestId);
                var snapshot = Assert.Single(live.Questions);
                Assert.Equal(source.Questions.Single().QuestionId, snapshot.QuestionId);
                Assert.Equal(snapshot.QuestionId, snapshot.OriginalQuestionId);
                Assert.Equal(2, live.TotalPoints);
                Assert.Equal("7", snapshot.Answer.SubmittedAnswer);
                var historical = await LoadAttemptAsync(db, Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002"));
                Assert.Null(historical.StudentId);
                Assert.Null(historical.TestId);
                Assert.NotEqual(Guid.Empty, historical.StudentReference);
                Assert.NotEqual(Guid.Empty, historical.OriginalTestId);
                Assert.Null(Assert.Single(historical.Questions).QuestionId);
                Assert.Equal("Deleted source question", historical.Questions.Single().Text);
                Assert.Equal(0, historical.TotalPoints);

                using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.ConfigureTestServices(services =>
                        services.ConfigureDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString)));
                });
                using var client = app.CreateClient();
                var loginForm = await client.GetStringAsync("/Identity/Account/Login");
                var token = Regex.Match(loginForm, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
                Assert.True(token.Success);
                using var login = await client.PostAsync("/Identity/Account/Login", new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["Input.Email"] = "legacy@example.test",
                        ["Input.Password"] = "Migration-test!7",
                        ["__RequestVerificationToken"] = System.Net.WebUtility.HtmlDecode(token.Groups[1].Value)
                    }));
                Assert.Contains("Hello legacy@example.test", await login.Content.ReadAsStringAsync());
                using var manage = await client.GetAsync("/Identity/Account/Manage/Index");
                Assert.Equal(System.Net.HttpStatusCode.OK, manage.StatusCode);

                await using var scope = app.Services.CreateAsyncScope();
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
                var migratedUser = await users.FindByEmailAsync("legacy@example.test");
                Assert.NotNull(migratedUser);
                Assert.True(await users.CheckPasswordAsync(migratedUser, "Migration-test!7"));
                Assert.True(await users.IsInRoleAsync(migratedUser, AppRoles.Teacher));
                Assert.Contains(await users.GetClaimsAsync(migratedUser), claim => claim.Type == "legacy-user-claim");
                var role = await roles.FindByNameAsync(AppRoles.Teacher);
                Assert.NotNull(role);
                Assert.Contains(await roles.GetClaimsAsync(role), claim => claim.Type == "legacy-role-claim");
                Assert.Equal(migratedUser.Id, (await users.FindByLoginAsync("LegacyProvider", "legacy-external-id"))!.Id);
                Assert.Equal("legacy-token", await users.GetAuthenticationTokenAsync(migratedUser, "LegacyProvider", "token"));

                var claim = new Claim("new-claim", "new-value");
                Assert.True((await users.AddClaimAsync(migratedUser, claim)).Succeeded);
                Assert.True((await users.RemoveClaimAsync(migratedUser, claim)).Succeeded);
                Assert.True((await roles.AddClaimAsync(role, claim)).Succeeded);
                Assert.True((await roles.RemoveClaimAsync(role, claim)).Succeeded);

                // Every persisted record ID and relationship ID is now a GUID.
                foreach (var entity in db.Model.GetEntityTypes())
                {
                    foreach (var property in entity.GetProperties().Where(property =>
                        property.Name.EndsWith("Id", StringComparison.Ordinal) || property.Name == "StudentReference"))
                    {
                        Assert.Equal(typeof(Guid), Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType);
                    }
                }
                Assert.False(db.Database.HasPendingModelChanges());
            }
            finally
            {
                await db.Database.EnsureDeletedAsync();
            }
        }

        private static Task<Meth.Models.TestAttempt> LoadAttemptAsync(ApplicationDbContext db, Guid id) =>
            db.TestAttempts.Include(attempt => attempt.Questions).ThenInclude(question => question.Answer)
                .SingleAsync(attempt => attempt.Id == id);

        private const string LegacyData = """
            SET QUOTED_IDENTIFIER ON;
            SET ANSI_NULLS ON;
            INSERT INTO AspNetUsers (Id, UserName, NormalizedUserName, Email, NormalizedEmail,
                EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp,
                PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
            VALUES
                (N'legacy-user', N'legacy@example.test', N'LEGACY@EXAMPLE.TEST', N'legacy@example.test', N'LEGACY@EXAMPLE.TEST',
                 1, @passwordHash, N'legacy-security', N'legacy-concurrency', 0, 0, 1, 0),
                (N'11111111-2222-3333-4444-555555555555', N'guid@example.test', N'GUID@EXAMPLE.TEST', N'guid@example.test', N'GUID@EXAMPLE.TEST',
                 1, @passwordHash, N'guid-security', N'guid-concurrency', 0, 0, 1, 0);
            INSERT INTO AspNetRoles (Id, Name, NormalizedName) VALUES (N'legacy-role', N'Teacher', N'TEACHER');
            INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (N'legacy-user', N'legacy-role');
            INSERT INTO AspNetUserClaims (UserId, ClaimType, ClaimValue) VALUES (N'legacy-user', N'legacy-user-claim', N'value');
            INSERT INTO AspNetRoleClaims (RoleId, ClaimType, ClaimValue) VALUES (N'legacy-role', N'legacy-role-claim', N'value');
            INSERT INTO AspNetUserLogins (LoginProvider, ProviderKey, UserId) VALUES (N'LegacyProvider', N'legacy-external-id', N'legacy-user');
            INSERT INTO AspNetUserTokens (UserId, LoginProvider, Name, Value) VALUES (N'legacy-user', N'LegacyProvider', N'token', N'legacy-token');
            INSERT INTO Topics (Name) VALUES (N'Legacy topic');
            INSERT INTO Tests (Title, Difficulty, IsPublished) VALUES (N'Legacy test', 1, 1);
            INSERT INTO Questions (TopicId, Type, Text, Difficulty, MaxPoints, AnswerConfig, Solution)
                VALUES (1, N'Numeric', N'Legacy question', 1, 2, N'{"values":["7"]}', N'["The answer is 7."]');
            INSERT INTO TestQuestions (TestId, QuestionId, Position) VALUES (1, 1, 1);
            INSERT INTO TestAttempts (Id, StudentId, StudentReference, TestId, OriginalTestId, Title,
                Difficulty, StartedAtUtc, CompletedAtUtc, State, TotalPoints, MaxPoints, QuestionCount, Revision)
            VALUES
                ('aaaaaaaa-0000-0000-0000-000000000001', N'legacy-user', N'legacy-user', 1, 1, N'Legacy test',
                 1, '2026-12-01', '2026-12-02', N'Finalized', 2, 2, 1, NEWID()),
                ('aaaaaaaa-0000-0000-0000-000000000002', NULL, N'deleted-user', NULL, 999, N'Deleted test',
                 1, '2026-12-01', '2026-12-02', N'Finalized', 0, 2, 1, NEWID());
            INSERT INTO AttemptQuestions (Id, AttemptId, QuestionId, OriginalQuestionId, Position,
                Type, Text, TopicName, Difficulty, MaxPoints, AnswerConfig, Hints, Solution, ContractVersion)
            VALUES
                ('bbbbbbbb-0000-0000-0000-000000000001', 'aaaaaaaa-0000-0000-0000-000000000001', 1, 1, 1,
                 N'Numeric', N'Legacy question', N'Legacy topic', 1, 2, N'{"values":["7"]}', N'[]', N'["The answer is 7."]', 1),
                ('bbbbbbbb-0000-0000-0000-000000000002', 'aaaaaaaa-0000-0000-0000-000000000002', NULL, 999, 1,
                 N'Numeric', N'Deleted source question', N'Deleted topic', 1, 2, N'{"values":["7"]}', N'[]', N'["The answer is 7."]', 1);
            INSERT INTO AttemptAnswers (AttemptQuestionId, SubmittedAnswer, PointsAwarded)
                VALUES ('bbbbbbbb-0000-0000-0000-000000000001', N'7', 2),
                       ('bbbbbbbb-0000-0000-0000-000000000002', NULL, 0);
            """;
    }
}
