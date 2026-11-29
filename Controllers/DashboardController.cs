using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.ViewModels;

namespace SchoolManagement.Controllers
{
    [Authorize]
    public class DashboardController : Controller
    {
        private readonly SchoolDbContext _context;

        public DashboardController(SchoolDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            if (User.IsInRole("Admin") || User.IsInRole("Principal"))
                return RedirectToAction("Admin");

            if (User.IsInRole("Teacher"))
                return RedirectToAction("Teacher");

            if (User.IsInRole("Student"))
                return RedirectToAction("Student");

            return Forbid();
        }

        [Authorize(Roles = "Admin,Principal")]
        public async Task<IActionResult> Admin()
        {
            ViewBag.StudentCount =
                await _context.Students.CountAsync(x => x.IsActive);

            ViewBag.ClassCount =
                await _context.Classes.CountAsync();

            ViewBag.TeacherCount = await _context.Teachers.CountAsync(x => x.IsActive);
            ViewBag.SubjectCount = await _context.Subjects.CountAsync(x => x.IsActive);
            var activeYear = await _context.AcademicYears.AsNoTracking().SingleOrDefaultAsync(x => x.IsActive);
            ViewBag.ActiveYearName = activeYear?.Name ?? "No active year";
            ViewBag.EnrollmentCount = activeYear is null ? 0 : await _context.Enrollments.CountAsync(x => x.AcademicYearId == activeYear.AcademicYearId && x.Status == Models.EnrollmentStatus.Active);
            var today = DateOnly.FromDateTime(DateTime.Today);
            ViewBag.AttendanceCount = activeYear is null ? 0 : await _context.Attendance.CountAsync(x => x.Date == today && x.Enrollment!.AcademicYearId == activeYear.AcademicYearId);
            ViewBag.PresentCount = activeYear is null ? 0 : await _context.Attendance.CountAsync(x => x.Date == today && x.Enrollment!.AcademicYearId == activeYear.AcademicYearId && (x.Status == Models.AttendanceStatus.Present || x.Status == Models.AttendanceStatus.Late));

            return View();
        }

        [Authorize(Roles = "Teacher")]
        public async Task<IActionResult> Teacher(CancellationToken ct)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var teacherId = await _context.Users.Where(u => u.Id == userId).Select(u => u.TeacherId).SingleOrDefaultAsync(ct);
            if (teacherId is null) return Forbid();
            var year = await _context.AcademicYears.AsNoTracking().SingleOrDefaultAsync(x => x.IsActive, ct);
            var teacher = await _context.Teachers.AsNoTracking().SingleOrDefaultAsync(x => x.TeacherId == teacherId, ct);
            if (teacher is null || !teacher.IsActive) return Forbid();
            var assignments = year is null ? new List<TeacherAssignment>() : await _context.TeacherAssignments.AsNoTracking()
                .Include(x => x.ClassSubject)!.ThenInclude(x => x!.Class)
                .Include(x => x.ClassSubject)!.ThenInclude(x => x!.Subject)
                .Where(x => x.TeacherId == teacherId && x.AcademicYearId == year.AcademicYearId)
                .OrderBy(x => x.ClassSubject!.Class!.ClassName).ToListAsync(ct);
            var assignedClassIds = assignments.Select(x => x.ClassSubject!.ClassId).Distinct().ToArray();
            var students = year is null || assignedClassIds.Length == 0
                ? new List<Enrollment>()
                : await _context.Enrollments.AsNoTracking()
                    .Include(x => x.Student)
                    .Include(x => x.Section)!.ThenInclude(x => x!.Class)
                    .Where(x => x.AcademicYearId == year.AcademicYearId && x.Status == EnrollmentStatus.Active && assignedClassIds.Contains(x.Section!.ClassId))
                    .OrderBy(x => x.Section!.Class!.ClassName).ThenBy(x => x.Section!.Name).ThenBy(x => x.RollNumber)
                    .ToListAsync(ct);
            return View(new TeacherPortalViewModel
            {
                TeacherName = teacher.TeacherName,
                AcademicYearName = year?.Name ?? "No active academic year",
                Assignments = assignments,
                Students = students
            });
        }

        [Authorize(Roles = "Student")]
        public async Task<IActionResult> Student(CancellationToken ct)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var studentId = await _context.Users.Where(u => u.Id == userId).Select(u => u.StudentId).SingleOrDefaultAsync(ct);
            if (studentId is null) return Forbid();
            var student = await _context.Students.AsNoTracking().SingleOrDefaultAsync(x => x.StudentId == studentId && x.IsActive, ct);
            if (student is null) return Forbid();
            var enrollment = await _context.Enrollments.AsNoTracking().Include(x => x.Section)!.ThenInclude(x => x!.Class).Include(x => x.AcademicYear)
                .Where(x => x.StudentId == studentId && x.Status == EnrollmentStatus.Active && x.AcademicYear!.IsActive)
                .OrderByDescending(x => x.AcademicYear!.StartsOn).FirstOrDefaultAsync(ct);
            if (enrollment is null)
                return View(new StudentPortalViewModel { StudentName = student.StudentName, AdmissionNumber = student.AdmissionNumber });

            var attendance = await _context.Attendance.AsNoTracking().Where(x => x.EnrollmentId == enrollment.EnrollmentId).OrderByDescending(x => x.Date).Take(10).ToListAsync(ct);
            var subjects = await _context.ClassSubjects.AsNoTracking()
                .Where(x => x.ClassId == enrollment.Section!.ClassId && x.Subject!.IsActive)
                .Select(x => x.Subject!)
                .OrderBy(x => x.Name)
                .Distinct()
                .ToListAsync(ct);
            var attendanceDays = await _context.Attendance.CountAsync(x => x.EnrollmentId == enrollment.EnrollmentId, ct);
            var presentDays = await _context.Attendance.CountAsync(x => x.EnrollmentId == enrollment.EnrollmentId && (x.Status == AttendanceStatus.Present || x.Status == AttendanceStatus.Late), ct);
            var marks = await _context.Marks.AsNoTracking().Include(x => x.ExamSubject)!.ThenInclude(x => x!.Exam)
                .Include(x => x.ExamSubject)!.ThenInclude(x => x!.ClassSubject)!.ThenInclude(x => x!.Subject)
                .Where(x => x.EnrollmentId == enrollment.EnrollmentId).OrderByDescending(x => x.UpdatedAtUtc).Take(10).ToListAsync(ct);
            var allMarks = await _context.Marks.AsNoTracking().Include(x => x.ExamSubject).Where(x => x.EnrollmentId == enrollment.EnrollmentId).ToListAsync(ct);
            var maximum = allMarks.Sum(x => x.ExamSubject?.MaximumMarks ?? 0);
            decimal? average = maximum <= 0 ? null : allMarks.Sum(x => x.MarksObtained) / maximum * 100;
            return View(new StudentPortalViewModel
            {
                StudentName = student.StudentName,
                AdmissionNumber = student.AdmissionNumber,
                ClassName = $"{enrollment.Section?.Class?.ClassName} · {enrollment.Section?.Name}",
                AcademicYearName = enrollment.AcademicYear?.Name,
                AttendanceDays = attendanceDays,
                PresentDays = presentDays,
                AveragePercent = average,
                Subjects = subjects,
                RecentAttendance = attendance,
                RecentMarks = marks
            });
        }
    }
}
