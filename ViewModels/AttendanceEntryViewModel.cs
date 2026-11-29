using System.ComponentModel.DataAnnotations;
using SchoolManagement.Models;

namespace SchoolManagement.ViewModels;

public sealed class AttendanceEntryViewModel
{
    public int SectionId { get; set; }
    public int AcademicYearId { get; set; }
    public DateOnly Date { get; set; }
    public IReadOnlyList<AttendanceEntryRowViewModel> Rows { get; init; } = [];
}

public sealed class AttendanceEntryRowViewModel
{
    public int? AttendanceRecordId { get; set; }
    public int EnrollmentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string AdmissionNumber { get; set; } = string.Empty;
    public string RollNumber { get; set; } = string.Empty;
    public AttendanceStatus Status { get; set; }
    [StringLength(240)] public string? Note { get; set; }
}

public sealed class AttendanceSubmission
{
    [Range(1, int.MaxValue)] public int SectionId { get; set; }
    [Range(1, int.MaxValue)] public int AcademicYearId { get; set; }
    [Required] public DateOnly Date { get; set; }
    public List<AttendanceEntryRowViewModel> Rows { get; set; } = [];
}
