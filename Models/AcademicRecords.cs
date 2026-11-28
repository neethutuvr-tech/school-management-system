using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.Models;

public sealed class AcademicYear
{
    public int AcademicYearId { get; set; }
    [Required, StringLength(32)] public string Name { get; set; } = string.Empty;
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public bool IsActive { get; set; }
    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
}

public sealed class SchoolSection
{
    public int SectionId { get; set; }
    public int ClassId { get; set; }
    public Class? Class { get; set; }
    [Required, StringLength(30)] public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
}

public enum EnrollmentStatus { Active, Withdrawn, Completed }
public enum AttendanceStatus { Present, Absent, Late, Excused }

public sealed class Enrollment
{
    public int EnrollmentId { get; set; }
    public int StudentId { get; set; }
    public Student? Student { get; set; }
    public int SectionId { get; set; }
    public SchoolSection? Section { get; set; }
    public int AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }
    [Required, StringLength(20)] public string RollNumber { get; set; } = string.Empty;
    public DateOnly EnrolledOn { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Active;
    public ICollection<AttendanceRecord> Attendance { get; set; } = new List<AttendanceRecord>();
    public ICollection<Mark> Marks { get; set; } = new List<Mark>();
}

public sealed class Subject
{
    public int SubjectId { get; set; }
    [Required, StringLength(20)] public string Code { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public ICollection<ClassSubject> ClassSubjects { get; set; } = new List<ClassSubject>();
}

public sealed class ClassSubject
{
    public int ClassSubjectId { get; set; }
    public int ClassId { get; set; }
    public Class? Class { get; set; }
    public int SubjectId { get; set; }
    public Subject? Subject { get; set; }
    public ICollection<TeacherAssignment> TeacherAssignments { get; set; } = new List<TeacherAssignment>();
    public ICollection<ExamSubject> ExamSubjects { get; set; } = new List<ExamSubject>();
}

public sealed class TeacherAssignment
{
    public int TeacherAssignmentId { get; set; }
    public int TeacherId { get; set; }
    public Teacher? Teacher { get; set; }
    public int ClassSubjectId { get; set; }
    public ClassSubject? ClassSubject { get; set; }
    public int AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }
}

public sealed class AttendanceRecord
{
    public int AttendanceRecordId { get; set; }
    public int EnrollmentId { get; set; }
    public Enrollment? Enrollment { get; set; }
    public DateOnly Date { get; set; }
    public AttendanceStatus Status { get; set; }
    [StringLength(240)] public string? Note { get; set; }
    [StringLength(450)] public string? MarkedByUserId { get; set; }
}

public sealed class Exam
{
    public int ExamId { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = string.Empty;
    public int AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }
    public DateOnly ExamDate { get; set; }
    public ICollection<ExamSubject> ExamSubjects { get; set; } = new List<ExamSubject>();
}

public sealed class ExamSubject
{
    public int ExamSubjectId { get; set; }
    public int ExamId { get; set; }
    public Exam? Exam { get; set; }
    public int ClassSubjectId { get; set; }
    public ClassSubject? ClassSubject { get; set; }
    public decimal MaximumMarks { get; set; }
    public decimal PassMarks { get; set; }
    public ICollection<Mark> Marks { get; set; } = new List<Mark>();
}

public sealed class Mark
{
    public int MarkId { get; set; }
    public int ExamSubjectId { get; set; }
    public ExamSubject? ExamSubject { get; set; }
    public int EnrollmentId { get; set; }
    public Enrollment? Enrollment { get; set; }
    public decimal MarksObtained { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    [StringLength(450)] public string? EnteredByUserId { get; set; }
}

public sealed class KnowledgeDocument
{
    public int KnowledgeDocumentId { get; set; }
    [Required, StringLength(180)] public string Title { get; set; } = string.Empty;
    [Required, StringLength(180)] public string FileName { get; set; } = string.Empty;
    public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;
    public int ChunkCount { get; set; }
    public ICollection<KnowledgeChunk> Chunks { get; set; } = new List<KnowledgeChunk>();
}

public sealed class KnowledgeChunk
{
    public int KnowledgeChunkId { get; set; }
    public int KnowledgeDocumentId { get; set; }
    public KnowledgeDocument? Document { get; set; }
    public int ChunkNumber { get; set; }
    [Required] public string Content { get; set; } = string.Empty;
    public string? EmbeddingJson { get; set; }
}
