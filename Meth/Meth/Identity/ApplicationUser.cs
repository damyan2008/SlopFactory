using Microsoft.AspNetCore.Identity;

namespace Meth.Identity
{
    public class ApplicationUser : IdentityUser<Guid>
    {
        public ApplicationUser() => Id = Guid.NewGuid();
    }
}
