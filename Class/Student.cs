namespace SchoolManagement.Models
{
    public class StudentRecord
    {
        public int StudentId { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string AdmissionNumber { get; set; } = string.Empty;
        public int? Age { get; set; }
        public string? Gender { get; set; }
        public string? ImagePath { get; set; }
        public int ClassId { get; set; }
    }
}
