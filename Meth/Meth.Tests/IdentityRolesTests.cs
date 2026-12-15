using System.Net;
using System.Text.RegularExpressions;
using Meth.Data;
using Meth.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Meth.Tests
{
    public class IdentityRolesTests(SqlServerDatabaseFixture fixture) : IClassFixture<SqlServerDatabaseFixture>
    {
        [Fact]
        public async Task Startup_creates_missing_roles_and_preserves_existing_memberships_when_repeated()
        {
            using var app = CreateApp();
            using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await using var scope = app.Services.CreateAsyncScope();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = UniqueEmail(), EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, AppRoles.Parent)).Succeeded);

            await IdentityBootstrap.EnsureRolesAsync(scope.ServiceProvider);
            await IdentityBootstrap.EnsureRolesAsync(scope.ServiceProvider);

            Assert.Equal(4, await roles.Roles.CountAsync());
            Assert.True(await users.IsInRoleAsync(user, AppRoles.Parent));
        }

        [Fact]
        public async Task Public_registration_assigns_only_Student_even_when_privileged_roles_are_posted()
        {
            using var app = CreateApp();
            using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var email = UniqueEmail();

            using var response = await RegisterAsync(client, email);

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("/Account/RegisterConfirmation", response.Headers.Location!.OriginalString);
            await using var scope = app.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.Equal(new[] { AppRoles.Student }, await users.GetRolesAsync(user));
        }

        [Fact]
        public async Task Failed_Student_assignment_rolls_back_the_account_and_allows_registration_to_be_retried()
        {
            var email = UniqueEmail();
            using (var failingApp = CreateApp(rejectStudentAssignment: true))
            using (var client = failingApp.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }))
            {
                using var response = await RegisterAsync(client, email);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var html = await response.Content.ReadAsStringAsync();
                Assert.Contains("Student membership could not be assigned.", html);
                Assert.DoesNotContain("confirm-link", html);
                await using var scope = failingApp.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                Assert.False(await db.Users.AnyAsync(user => user.Email == email));
            }

            using var app = CreateApp();
            using var retryClient = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var retry = await RegisterAsync(retryClient, email);
            Assert.Equal(HttpStatusCode.Redirect, retry.StatusCode);
        }

        [Fact]
        public async Task Teacher_provisioning_is_repeatable_preserves_Student_and_rejects_unknown_or_ambiguous_emails()
        {
            using var app = CreateApp();
            using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var email = UniqueEmail();
            using var registration = await RegisterAsync(client, email);
            Assert.Equal(HttpStatusCode.Redirect, registration.StatusCode);
            await using var scope = app.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;

            Assert.Contains("was granted", await IdentityBootstrap.ProvisionTeacherAsync(services, $"  {email.ToUpperInvariant()}  "));
            Assert.Contains("already has", await IdentityBootstrap.ProvisionTeacherAsync(services, email));
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.Equal(new[] { AppRoles.Student, AppRoles.Teacher }, (await users.GetRolesAsync(user)).Order());
            var db = services.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(2, await db.UserRoles.CountAsync(role => role.UserId == user.Id));

            var missing = await Assert.ThrowsAsync<InvalidOperationException>(
                () => IdentityBootstrap.ProvisionTeacherAsync(services, UniqueEmail()));
            Assert.Contains("No account", missing.Message);
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => IdentityBootstrap.ProvisionTeacherAsync(services, "invalid-email"));

            var duplicate = new ApplicationUser { UserName = UniqueEmail(), Email = email };
            Assert.True((await users.CreateAsync(duplicate)).Succeeded);
            var ambiguous = await Assert.ThrowsAsync<InvalidOperationException>(
                () => IdentityBootstrap.ProvisionTeacherAsync(services, email));
            Assert.Contains("Multiple accounts", ambiguous.Message);
            Assert.False(await users.IsInRoleAsync(duplicate, AppRoles.Teacher));
        }

        private WebApplicationFactory<Program> CreateApp(bool rejectStudentAssignment = false)
        {
            return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("ConnectionStrings:DefaultConnection", fixture.ConnectionString);
                builder.ConfigureTestServices(services =>
                {
                    services.ConfigureDbContext<ApplicationDbContext>(options => options.UseSqlServer(fixture.ConnectionString));
                    if (rejectStudentAssignment)
                    {
                        services.AddScoped<UserManager<ApplicationUser>, RejectStudentRoleUserManager>();
                    }
                });
            });
        }

        private static async Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email)
        {
            // Avoid following the successful redirect so the handler's success/failure boundary is observable.
            using var page = await client.GetAsync("/Identity/Account/Register");
            page.EnsureSuccessStatusCode();
            var html = await page.Content.ReadAsStringAsync();
            var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
            Assert.True(token.Success);
            return await client.PostAsync("/Identity/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = "Valid-test-password!7",
                ["Input.ConfirmPassword"] = "Valid-test-password!7",
                ["Input.Role"] = AppRoles.Teacher,
                ["Role"] = AppRoles.Admin,
                ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
            }));
        }

        private static string UniqueEmail() => $"identity-{Guid.NewGuid():N}@example.test";

        private sealed class RejectStudentRoleUserManager(
            IUserStore<ApplicationUser> store,
            IOptions<IdentityOptions> options,
            IPasswordHasher<ApplicationUser> passwordHasher,
            IEnumerable<IUserValidator<ApplicationUser>> userValidators,
            IEnumerable<IPasswordValidator<ApplicationUser>> passwordValidators,
            ILookupNormalizer normalizer,
            IdentityErrorDescriber errors,
            IServiceProvider services,
            ILogger<UserManager<ApplicationUser>> logger)
            : UserManager<ApplicationUser>(store, options, passwordHasher, userValidators, passwordValidators, normalizer, errors, services, logger)
        {
            public override Task<IdentityResult> AddToRoleAsync(ApplicationUser user, string role)
            {
                return Task.FromResult(IdentityResult.Failed(new IdentityError
                {
                    Code = "StudentAssignmentFailed",
                    Description = "Student membership could not be assigned."
                }));
            }
        }
    }
}
