
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SchoolManagement.Models
{
    [Table("Students", Schema = "dbo")]
    public class Student
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int StudentId { get; set; }

        [Required]
        [StringLength(100)]
        public string StudentName { get; set; } = string.Empty;

        [Required]
        [StringLength(30)]
        public string AdmissionNumber { get; set; } = string.Empty;

        [Range(1, 120)]
        public int? Age { get; set; }

        [StringLength(10)]
        public string? Gender { get; set; }

        [StringLength(255)]
        public string? ImagePath { get; set; }

        public bool IsActive { get; set; } = true;

        public int ClassId { get; set; }

        public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();

        [ForeignKey(nameof(ClassId))]
        public Class? Class { get; set; }
    }
}
