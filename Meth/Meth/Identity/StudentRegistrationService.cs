using Meth.Data;
using Microsoft.AspNetCore.Identity;

namespace Meth.Identity
{
    public class StudentRegistrationService(ApplicationDbContext db, UserManager<ApplicationUser> users)
    {
        public async Task<(ApplicationUser User, IdentityResult Result)> RegisterAsync(string email, string password)
        {
            var user = new ApplicationUser { UserName = email, Email = email };
            await using var transaction = await db.Database.BeginTransactionAsync();
            var result = await users.CreateAsync(user, password);
            if (result.Succeeded)
            {
                result = await users.AddToRoleAsync(user, AppRoles.Student);
            }
            if (result.Succeeded)
            {
                await transaction.CommitAsync();
            }
            return (user, result);
        }
    }
}
