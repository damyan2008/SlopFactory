using Microsoft.AspNetCore.Identity;

namespace Meth.Identity
{
    public class ApplicationUserClaim : IdentityUserClaim<Guid>
    {
        public Guid ClaimId { get; set; } = Guid.NewGuid();
    }
}
