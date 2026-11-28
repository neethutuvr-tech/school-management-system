using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.ViewModels;

public sealed class AcademicYearInput
{
    [Required, StringLength(32)] public string Name { get; set; } = string.Empty;
    [Required] public DateOnly StartsOn { get; set; }
    [Required] public DateOnly EndsOn { get; set; }
    public bool IsActive { get; set; }
}

public sealed class SchoolSectionInput
{
    [Range(1, int.MaxValue)] public int ClassId { get; set; }
    [Required, StringLength(30)] public string Name { get; set; } = string.Empty;
}

public sealed class EnrollmentInput
{
    [Range(1, int.MaxValue)] public int StudentId { get; set; }
    [Range(1, int.MaxValue)] public int SectionId { get; set; }
    [Range(1, int.MaxValue)] public int AcademicYearId { get; set; }
    [Required, StringLength(20)] public string RollNumber { get; set; } = string.Empty;
}

public sealed class AcademicOperationsViewModel
{
    public IReadOnlyList<Models.AcademicYear> AcademicYears { get; init; } = [];
    public IReadOnlyList<Models.SchoolSection> Sections { get; init; } = [];
    public IReadOnlyList<Models.Enrollment> Enrollments { get; init; } = [];
    public int ActiveEnrollmentCount { get; init; }
}
