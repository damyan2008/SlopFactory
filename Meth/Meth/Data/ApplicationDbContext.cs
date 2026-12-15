using Meth.Identity;
using Meth.Models;
using Meth.Validation;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Meth.Data
{
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser, ApplicationRole, Guid, ApplicationUserClaim, IdentityUserRole<Guid>, IdentityUserLogin<Guid>, ApplicationRoleClaim, IdentityUserToken<Guid>>(options)
    {
        public DbSet<Topic> Topics => Set<Topic>();
        public DbSet<Test> Tests => Set<Test>();
        public DbSet<Question> Questions => Set<Question>();
        public DbSet<TestQuestion> TestQuestions => Set<TestQuestion>();
        public DbSet<TestAttempt> TestAttempts => Set<TestAttempt>();
        public DbSet<AttemptQuestion> AttemptQuestions => Set<AttemptQuestion>();
        public DbSet<AttemptAnswer> AttemptAnswers => Set<AttemptAnswer>();
        public DbSet<Class> Classes => Set<Class>();
        public DbSet<TeacherClass> TeacherClasses => Set<TeacherClass>();
        public DbSet<StudentClass> StudentClasses => Set<StudentClass>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);   // Identity tables

            builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ValidateQuestionContent();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            ValidateQuestionContent();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        /// <summary>
        /// Rejects any added or modified question whose content breaks the grading contract
        /// (docs/question-grading-contract.md §5.3) before anything reaches the database.
        /// </summary>
        private void ValidateQuestionContent()
        {
            foreach (var entry in ChangeTracker.Entries<Question>())
            {
                if (entry.State is not (EntityState.Added or EntityState.Modified))
                {
                    continue;
                }

                var errors = QuestionContentValidator.Validate(entry.Entity);
                if (errors.Count > 0)
                {
                    throw new QuestionContentException(errors);
                }
            }
        }
    }
}
