using Meth.Identity;

namespace Meth.Models
{
    public class StudentClass
    {
        public Guid ClassId { get; set; }
        public Class Class { get; set; } = null!;
        public Guid StudentId { get; set; }
        public ApplicationUser Student { get; set; } = null!;
    }
}
