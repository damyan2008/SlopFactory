using Meth.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Meth.Data.Configurations
{
    public class StudentClassConfiguration : IEntityTypeConfiguration<StudentClass>
    {
        public void Configure(EntityTypeBuilder<StudentClass> builder)
        {
            builder.HasKey(assignment => new { assignment.ClassId, assignment.StudentId });
            builder.HasOne(assignment => assignment.Class).WithMany(group => group.Students)
                .HasForeignKey(assignment => assignment.ClassId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(assignment => assignment.Student).WithMany()
                .HasForeignKey(assignment => assignment.StudentId).OnDelete(DeleteBehavior.Cascade);
            builder.HasIndex(assignment => assignment.StudentId);
        }
    }
}
