using Meth.Identity;

namespace Meth.Models
{
    public class TeacherClass
    {
        public Guid ClassId { get; set; }
        public Class Class { get; set; } = null!;
        public Guid TeacherId { get; set; }
        public ApplicationUser Teacher { get; set; } = null!;
    }
}
