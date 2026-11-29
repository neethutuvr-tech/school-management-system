using System.ComponentModel.DataAnnotations;
using SchoolManagement.Models;

namespace SchoolManagement.ViewModels;

public sealed class ExamIndexViewModel
{
    public IReadOnlyList<Exam> Exams { get; init; } = [];
}

public sealed class CreateExamInput
{
    [Required, StringLength(100)] public string Name { get; set; } = string.Empty;
    [Range(1, int.MaxValue)] public int AcademicYearId { get; set; }
    [Range(1, int.MaxValue)] public int ClassSubjectId { get; set; }
    public DateOnly ExamDate { get; set; }
    [Range(typeof(decimal), "0.01", "10000")] public decimal MaximumMarks { get; set; }
    [Range(typeof(decimal), "0", "10000")] public decimal PassMarks { get; set; }
}

public sealed class MarkEntryRowViewModel
{
    public int? MarkId { get; set; }
    public int EnrollmentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string RollNumber { get; set; } = string.Empty;
    public decimal? MarksObtained { get; set; }
}

public sealed class MarksEntryViewModel
{
    public int ExamSubjectId { get; init; }
    public string ExamName { get; init; } = string.Empty;
    public string SubjectName { get; init; } = string.Empty;
    public string ClassName { get; init; } = string.Empty;
    public string AcademicYearName { get; init; } = string.Empty;
    public decimal MaximumMarks { get; init; }
    public decimal PassMarks { get; init; }
    public IReadOnlyList<MarkEntryRowViewModel> Rows { get; init; } = [];
}

public sealed class MarksSubmission
{
    public int ExamSubjectId { get; set; }
    public List<MarkEntryRowViewModel> Rows { get; set; } = [];
}

public sealed class PerformanceReportViewModel
{
    public string ExamName { get; init; } = string.Empty;
    public string SubjectName { get; init; } = string.Empty;
    public string ClassName { get; init; } = string.Empty;
    public decimal MaximumMarks { get; init; }
    public decimal PassMarks { get; init; }
    public int RosterCount { get; init; }
    public int MarkedCount { get; init; }
    public int PassedCount { get; init; }
    public int BelowPassCount { get; init; }
    public decimal? Average { get; init; }
    public IReadOnlyList<MarkEntryRowViewModel> Students { get; init; } = [];
}
