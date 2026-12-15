using Meth.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Meth.Data.Configurations
{
    public class ClassConfiguration : IEntityTypeConfiguration<Class>
    {
        public void Configure(EntityTypeBuilder<Class> builder)
        {
            builder.ToTable("Classes", table => table.HasCheckConstraint("CK_Classes_Name_NotBlank", "LEN([Name]) > 0"));
            builder.HasKey(group => group.Id);
            builder.Property(group => group.Name).HasMaxLength(Class.NameMaxLength).IsRequired();
        }
    }
}
