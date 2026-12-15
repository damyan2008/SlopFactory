using Microsoft.AspNetCore.Identity;

namespace Meth.Identity
{
    public class ApplicationRoleClaim : IdentityRoleClaim<Guid>
    {
        public Guid ClaimId { get; set; } = Guid.NewGuid();
    }
}
