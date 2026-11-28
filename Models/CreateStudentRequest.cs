using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.Models
{
    public class CreateStudentRequest
    {
        [Required]
        [StringLength(100)]
        public string StudentName { get; set; } = string.Empty;

        [Required]
        [StringLength(30)]
        public string AdmissionNumber { get; set; } = string.Empty;

        public int? Age { get; set; }

        [StringLength(10)]
        public string? Gender { get; set; }

        public int ClassId { get; set; }
    }
}