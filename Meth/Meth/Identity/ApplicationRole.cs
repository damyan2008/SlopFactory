using Microsoft.AspNetCore.Identity;

namespace Meth.Identity
{
    public class ApplicationRole : IdentityRole<Guid>
    {
        public ApplicationRole() => Id = Guid.NewGuid();

        public ApplicationRole(string name) : this() => Name = name;
    }
}
