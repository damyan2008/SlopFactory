using System.ComponentModel.DataAnnotations;
using System.Data;
using Meth.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Meth.Identity
{
    internal static class IdentityBootstrap
    {
        public static async Task EnsureRolesAsync(IServiceProvider services)
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var roles = services.GetRequiredService<RoleManager<ApplicationRole>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            foreach (var role in new[] { AppRoles.Student, AppRoles.Parent, AppRoles.Teacher, AppRoles.Admin })
            {
                if (!await roles.RoleExistsAsync(role))
                {
                    EnsureSucceeded(await roles.CreateAsync(new ApplicationRole(role)), $"create the {role} role");
                }
            }

            await transaction.CommitAsync();
        }

        public static async Task<string> ProvisionTeacherAsync(IServiceProvider services, string email)
        {
            email = email.Trim();
            if (!new EmailAddressAttribute().IsValid(email))
            {
                throw new InvalidOperationException("Provide a valid email address for an existing account.");
            }

            var db = services.GetRequiredService<ApplicationDbContext>();
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            var normalizedEmail = users.NormalizeEmail(email);
            var matches = await users.Users
                .Where(user => user.NormalizedEmail == normalizedEmail)
                .OrderBy(user => user.Id)
                .Take(2)
                .ToListAsync();
            if (matches.Count == 0)
            {
                throw new InvalidOperationException("No account has that email address. Register the account before provisioning Teacher access.");
            }
            if (matches.Count > 1)
            {
                throw new InvalidOperationException("Multiple accounts have that email address. Resolve the duplicate emails before provisioning Teacher access.");
            }

            var teacher = matches[0];
            if (await users.IsInRoleAsync(teacher, AppRoles.Teacher))
            {
                return "The account already has Teacher access.";
            }

            EnsureSucceeded(await users.AddToRoleAsync(teacher, AppRoles.Teacher), "assign the Teacher role");
            await transaction.CommitAsync();
            return "Teacher access was granted. Sign in again to use the updated role.";
        }

        public static async Task ProvisionAdminAsync(IServiceProvider services, IConfiguration configuration)
        {
            var email = configuration["IdentityBootstrap:AdminEmail"]?.Trim();
            var password = configuration["IdentityBootstrap:AdminPassword"];
            if (string.IsNullOrEmpty(email) || !new EmailAddressAttribute().IsValid(email) || string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "Set IdentityBootstrap:AdminEmail to a valid email address and set IdentityBootstrap:AdminPassword before provisioning an admin.");
            }

            var db = services.GetRequiredService<ApplicationDbContext>();
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            var admin = await users.FindByNameAsync(email);
            if (admin is null)
            {
                var normalizedEmail = users.NormalizeEmail(email);
                if (await users.Users.AnyAsync(user => user.NormalizedEmail == normalizedEmail))
                {
                    throw new InvalidOperationException("The configured admin email belongs to an existing account. Choose an unused address.");
                }

                // This account is created by a trusted operator running the provisioning command.
                admin = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                EnsureSucceeded(await users.CreateAsync(admin, password), "create the admin account");
                EnsureSucceeded(await users.AddToRoleAsync(admin, AppRoles.Admin), "assign the Admin role");
            }
            else if (!await users.IsInRoleAsync(admin, AppRoles.Admin))
            {
                throw new InvalidOperationException("The configured admin username belongs to an existing non-admin account. Choose an unused address.");
            }
            else if (!await users.IsEmailConfirmedAsync(admin) || await users.IsLockedOutAsync(admin) || !await users.CheckPasswordAsync(admin, password))
            {
                throw new InvalidOperationException("The existing admin account must be confirmed, unlocked, and match the configured password.");
            }

            await transaction.CommitAsync();
        }

        private static void EnsureSucceeded(IdentityResult result, string operation)
        {
            if (!result.Succeeded)
            {
                var errors = string.Join(" ", result.Errors.Select(error => error.Description));
                throw new InvalidOperationException($"Could not {operation}. {errors}");
            }
        }
    }
}
