using System.Security.Claims;
using System.Text.Encodings.Web;
using Meth.Data;
using Meth.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Meth.Tests
{
    // Test-only routes exercise the production services without implementing future product pages.
    internal static class AuthorizationTestHost
    {
        public static WebApplicationFactory<Program> Create(string connectionString) =>
            new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureTestServices(services =>
                {
                    services.ConfigureDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));
                    services.AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = ProbeAuthenticationHandler.SchemeName;
                        options.DefaultChallengeScheme = ProbeAuthenticationHandler.SchemeName;
                        options.DefaultForbidScheme = ProbeAuthenticationHandler.SchemeName;
                    }).AddScheme<AuthenticationSchemeOptions, ProbeAuthenticationHandler>(
                        ProbeAuthenticationHandler.SchemeName, _ => { });
                    services.AddControllers(options => options.Filters.Add<ProbeExceptionFilter>())
                        .AddApplicationPart(typeof(AuthorizationProbeController).Assembly);
                    services.AddSingleton<IStartupFilter, ProbeStartupFilter>();
                });
            });

        private sealed class ProbeStartupFilter : IStartupFilter
        {
            public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseEndpoints(endpoints => endpoints.MapControllers());
                next(app);
            };
        }
    }

    internal sealed class ProbeAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "AuthorizationTests";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Guid.TryParse(Request.Headers["X-Test-Actor"], out var actorId))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, actorId.ToString()),
                new(ClaimTypes.Name, $"actor-{actorId}")
            };
            foreach (var role in Request.Headers["X-Test-Role"])
            {
                claims.Add(new Claim(ClaimTypes.Role, role!));
            }
            var identity = new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }

    internal sealed class ProbeExceptionFilter : IExceptionFilter
    {
        public void OnException(ExceptionContext context)
        {
            context.Result = context.Exception switch
            {
                KeyNotFoundException => new NotFoundResult(),
                UnauthorizedAccessException => new ForbidResult(),
                ArgumentException or InvalidOperationException => new BadRequestResult(),
                _ => null
            };
            context.ExceptionHandled = context.Result is not null;
        }
    }

    [Authorize]
    [ApiController]
    [Route("__authorization-tests")]
    public class AuthorizationProbeController(
        StudentAccessService access, AttemptService attempts, ClassAssignmentService assignments) : ControllerBase
    {
        [HttpGet("students")]
        public async Task<IActionResult> Students()
        {
            if (!await access.CanReviewStudentsAsync(User))
            {
                return Forbid();
            }
            var students = await access.VisibleStudents(User).Select(student => student.Id).ToListAsync();
            return Ok(new { count = students.Count, students });
        }

        [HttpGet("profiles/{studentId:guid}")]
        public async Task<IActionResult> Profile(Guid studentId)
        {
            var profile = await access.ReadableProfiles(User).Where(student => student.Id == studentId)
                .Select(student => new { student.Id, student.UserName, student.Email }).SingleOrDefaultAsync();
            return profile is null ? NotFound() : Ok(profile);
        }

        [HttpGet("attempts/{attemptId:guid}")]
        public async Task<IActionResult> Attempt(Guid attemptId)
        {
            var attempt = await attempts.LoadAsync(User, attemptId);
            return Ok(new { attempt.Id, attempt.StudentId, attempt.State, attempt.TotalPoints });
        }

        [HttpPost("tests/{testId:guid}/attempts")]
        public async Task<IActionResult> CreateAttempt(Guid testId)
        {
            var attempt = await attempts.CreateAsync(User, testId, DateTime.UtcNow);
            return Ok(new { attempt.Id, attempt.StudentId });
        }

        [HttpPost("attempts/{attemptId:guid}/answers")]
        public async Task<IActionResult> Answer(Guid attemptId, AnswerRequest request)
        {
            await attempts.SaveAnswerAsync(User, attemptId, request.QuestionId, request.Answer);
            return NoContent();
        }

        [HttpPost("classes/{classId:guid}/students/{studentId:guid}")]
        public async Task<IActionResult> StudentAssignment(Guid classId, Guid studentId, AssignmentRequest request)
        {
            await assignments.SetStudentAsync(User, classId, studentId, request.Assigned);
            return NoContent();
        }

        [HttpPost("classes/{classId:guid}/teachers/{teacherId:guid}")]
        public async Task<IActionResult> TeacherAssignment(Guid classId, Guid teacherId, AssignmentRequest request)
        {
            await assignments.SetTeacherAsync(User, classId, teacherId, request.Assigned);
            return NoContent();
        }

        public record AnswerRequest(Guid QuestionId, string? Answer);
        public record AssignmentRequest(bool Assigned);
    }
}
