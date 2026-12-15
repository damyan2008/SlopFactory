using Meth.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Meth.Data.Configurations
{
    public class TeacherClassConfiguration : IEntityTypeConfiguration<TeacherClass>
    {
        public void Configure(EntityTypeBuilder<TeacherClass> builder)
        {
            builder.HasKey(assignment => new { assignment.ClassId, assignment.TeacherId });
            builder.HasOne(assignment => assignment.Class).WithMany(group => group.Teachers)
                .HasForeignKey(assignment => assignment.ClassId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne(assignment => assignment.Teacher).WithMany()
                .HasForeignKey(assignment => assignment.TeacherId).OnDelete(DeleteBehavior.Cascade);
            builder.HasIndex(assignment => assignment.TeacherId);
        }
    }
}
