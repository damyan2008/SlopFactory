namespace Meth.Models
{
    public class Class
    {
        public const int NameMaxLength = 100;

        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public ICollection<TeacherClass> Teachers { get; set; } = new List<TeacherClass>();
        public ICollection<StudentClass> Students { get; set; } = new List<StudentClass>();
    }
}
