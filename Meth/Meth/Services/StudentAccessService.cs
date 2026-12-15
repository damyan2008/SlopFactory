using System.Security.Claims;
using Meth.Data;
using Meth.Identity;
using Meth.Models;
using Microsoft.EntityFrameworkCore;

namespace Meth.Services
{
    /// <summary>
    /// Database-scoped access rules for issue #25. Roles and class assignments are evaluated
    /// on each query, so old cookies cannot retain revoked privileges.
    /// </summary>
    public class StudentAccessService(ApplicationDbContext db)
    {
        internal IQueryable<Guid> UserIdsInRole(string roleName) =>
            from membership in db.UserRoles
            join role in db.Roles on membership.RoleId equals role.Id
            where role.NormalizedName == roleName.ToUpperInvariant()
            select membership.UserId;

        public IQueryable<ApplicationUser> VisibleStudents(ClaimsPrincipal caller)
        {
            if (!TryGetActorId(caller, out var actorId))
            {
                return db.Users.Where(student => false);
            }

            var students = UserIdsInRole(AppRoles.Student);
            var teachers = UserIdsInRole(AppRoles.Teacher);
            var admins = UserIdsInRole(AppRoles.Admin);
            return db.Users.AsNoTracking().Where(student => students.Contains(student.Id) &&
                (admins.Contains(actorId) ||
                 teachers.Contains(actorId) && db.TeacherClasses.Any(teacher =>
                     teacher.TeacherId == actorId && db.StudentClasses.Any(member =>
                         member.ClassId == teacher.ClassId && member.StudentId == student.Id))));
        }

        public IQueryable<ApplicationUser> ReadableProfiles(ClaimsPrincipal caller)
        {
            if (!TryGetActorId(caller, out var actorId))
            {
                return db.Users.Where(profile => false);
            }

            var visibleStudents = VisibleStudents(caller).Select(student => student.Id);
            var admins = UserIdsInRole(AppRoles.Admin);
            return db.Users.AsNoTracking().Where(profile => profile.Id == actorId || admins.Contains(actorId) || visibleStudents.Contains(profile.Id));
        }

        public IQueryable<TestAttempt> ReadableAttempts(ClaimsPrincipal caller)
        {
            if (!TryGetActorId(caller, out var actorId))
            {
                return db.TestAttempts.Where(attempt => false);
            }

            var students = UserIdsInRole(AppRoles.Student);
            var admins = UserIdsInRole(AppRoles.Admin);
            var visibleStudents = VisibleStudents(caller).Select(student => student.Id);
            return db.TestAttempts.AsNoTracking().Where(attempt =>
                attempt.StudentId == actorId && students.Contains(actorId) ||
                attempt.State == AttemptState.Finalized &&
                (admins.Contains(actorId) || attempt.StudentId.HasValue && visibleStudents.Contains(attempt.StudentId.Value)));
        }

        public IQueryable<TestAttempt> EditableAttempts(ClaimsPrincipal caller)
        {
            if (!TryGetActorId(caller, out var actorId))
            {
                return db.TestAttempts.Where(attempt => false);
            }

            var students = UserIdsInRole(AppRoles.Student);
            return db.TestAttempts.Where(attempt =>
                attempt.StudentId == actorId && attempt.State == AttemptState.Active && students.Contains(actorId));
        }

        public Task<Guid> RequireStudentAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default) =>
            RequireRoleAsync(caller, AppRoles.Student, cancellationToken);

        public Task<Guid> RequireAdminAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default) =>
            RequireRoleAsync(caller, AppRoles.Admin, cancellationToken);

        public async Task<bool> CanReviewStudentsAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default)
        {
            return TryGetActorId(caller, out var actorId) &&
                await UserIdsInRole(AppRoles.Teacher).Union(UserIdsInRole(AppRoles.Admin))
                    .AnyAsync(id => id == actorId, cancellationToken);
        }

        private async Task<Guid> RequireRoleAsync(ClaimsPrincipal caller, string role, CancellationToken cancellationToken)
        {
            if (!TryGetActorId(caller, out var actorId) ||
                !await UserIdsInRole(role).AnyAsync(id => id == actorId, cancellationToken))
            {
                throw new UnauthorizedAccessException("The signed-in account does not have the required access.");
            }
            return actorId;
        }

        private static bool TryGetActorId(ClaimsPrincipal caller, out Guid actorId)
        {
            actorId = Guid.Empty;
            return caller.Identity?.IsAuthenticated == true &&
                Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out actorId) && actorId != Guid.Empty;
        }
    }
}
