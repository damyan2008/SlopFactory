using Meth.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Meth.Data.Configurations
{
    public class ApplicationUserClaimConfiguration : IEntityTypeConfiguration<ApplicationUserClaim>
    {
        public void Configure(EntityTypeBuilder<ApplicationUserClaim> builder)
        {
            builder.Ignore(claim => claim.Id);
            builder.HasKey(claim => claim.ClaimId);
            builder.Property(claim => claim.ClaimId).HasColumnName("Id");
        }
    }
}
