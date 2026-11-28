using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.ViewModels;

public sealed class SubjectInput
{
    [Required, StringLength(20)] public string Code { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Name { get; set; } = string.Empty;
}

public sealed class ClassSubjectInput
{
    [Range(1, int.MaxValue)] public int ClassId { get; set; }
    [Range(1, int.MaxValue)] public int SubjectId { get; set; }
}

public sealed class TeacherAssignmentInput
{
    [Range(1, int.MaxValue)] public int TeacherId { get; set; }
    [Range(1, int.MaxValue)] public int ClassSubjectId { get; set; }
    [Range(1, int.MaxValue)] public int AcademicYearId { get; set; }
}
