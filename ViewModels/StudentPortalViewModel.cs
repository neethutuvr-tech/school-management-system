using SchoolManagement.Models;

namespace SchoolManagement.ViewModels;

public sealed class StudentPortalViewModel
{
    public string StudentName { get; init; } = string.Empty;
    public string AdmissionNumber { get; init; } = string.Empty;
    public string? ClassName { get; init; }
    public string? AcademicYearName { get; init; }
    public int AttendanceDays { get; init; }
    public int PresentDays { get; init; }
    public decimal? AveragePercent { get; init; }
    public IReadOnlyList<AttendanceRecord> RecentAttendance { get; init; } = [];
    public IReadOnlyList<Mark> RecentMarks { get; init; } = [];
}
