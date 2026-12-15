using System.Data;
using System.Security.Claims;
using Meth.Data;
using Meth.Identity;
using Meth.Models;
using Microsoft.EntityFrameworkCore;

namespace Meth.Services
{
    public class ClassAssignmentService(ApplicationDbContext db, StudentAccessService access)
    {
        public async Task<Class> CreateAsync(ClaimsPrincipal caller, string name, CancellationToken cancellationToken = default)
        {
            await access.RequireAdminAsync(caller, cancellationToken);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            name = name.Trim();
            if (name.Length > Class.NameMaxLength)
            {
                throw new ArgumentException($"Class names must be at most {Class.NameMaxLength} characters.", nameof(name));
            }
            var group = new Class { Name = name };
            db.Classes.Add(group);
            await db.SaveChangesAsync(cancellationToken);
            return group;
        }

        public async Task SetTeacherAsync(
            ClaimsPrincipal caller, Guid classId, Guid teacherId, bool assigned, CancellationToken cancellationToken = default)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await ValidateAssignmentAsync(caller, classId, teacherId, AppRoles.Teacher, assigned, cancellationToken);
            var existing = await db.TeacherClasses.SingleOrDefaultAsync(
                item => item.ClassId == classId && item.TeacherId == teacherId, cancellationToken);
            if (assigned && existing is null)
            {
                db.TeacherClasses.Add(new TeacherClass { ClassId = classId, TeacherId = teacherId });
            }
            else if (!assigned && existing is not null)
            {
                db.TeacherClasses.Remove(existing);
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        public async Task SetStudentAsync(
            ClaimsPrincipal caller, Guid classId, Guid studentId, bool assigned, CancellationToken cancellationToken = default)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await ValidateAssignmentAsync(caller, classId, studentId, AppRoles.Student, assigned, cancellationToken);
            var existing = await db.StudentClasses.SingleOrDefaultAsync(
                item => item.ClassId == classId && item.StudentId == studentId, cancellationToken);
            if (assigned && existing is null)
            {
                db.StudentClasses.Add(new StudentClass { ClassId = classId, StudentId = studentId });
            }
            else if (!assigned && existing is not null)
            {
                db.StudentClasses.Remove(existing);
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        public async Task DeleteAsync(ClaimsPrincipal caller, Guid classId, CancellationToken cancellationToken = default)
        {
            await access.RequireAdminAsync(caller, cancellationToken);
            await db.Classes.Where(group => group.Id == classId).ExecuteDeleteAsync(cancellationToken);
        }

        private async Task ValidateAssignmentAsync(
            ClaimsPrincipal caller, Guid classId, Guid userId, string role, bool assigned, CancellationToken cancellationToken)
        {
            await access.RequireAdminAsync(caller, cancellationToken);
            if (!await db.Classes.AnyAsync(group => group.Id == classId, cancellationToken))
            {
                throw new KeyNotFoundException("The class was not found.");
            }
            if (assigned && !await access.UserIdsInRole(role).AnyAsync(id => id == userId, cancellationToken))
            {
                throw new InvalidOperationException($"The assigned account must have the {role} role.");
            }
        }
    }
}
