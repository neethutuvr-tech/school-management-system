using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.ViewModels;

namespace SchoolManagement.Controllers;

[Authorize(Roles = "Admin,Principal,Teacher")]
public sealed class AssessmentsController(SchoolDbContext db) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var exams = await db.Exams.AsNoTracking().Include(x => x.AcademicYear)
            .Include(x => x.ExamSubjects).ThenInclude(x => x.ClassSubject)!.ThenInclude(x => x!.Class)
            .Include(x => x.ExamSubjects).ThenInclude(x => x.ClassSubject)!.ThenInclude(x => x!.Subject)
            .OrderByDescending(x => x.ExamDate).ToListAsync(ct);
        if (User.IsInRole("Teacher"))
        {
            var teacherId = await CurrentTeacherIdAsync(ct);
            if (teacherId is null) return Forbid();
            var assignments = await db.TeacherAssignments.AsNoTracking().Where(x => x.TeacherId == teacherId)
                .Select(x => new { x.AcademicYearId, x.ClassSubjectId }).ToListAsync(ct);
            foreach (var exam in exams)
                exam.ExamSubjects = exam.ExamSubjects.Where(p => assignments.Any(a => a.AcademicYearId == exam.AcademicYearId && a.ClassSubjectId == p.ClassSubjectId)).ToList();
            exams = exams.Where(x => x.ExamSubjects.Count > 0).ToList();
        }
        var years = await db.AcademicYears.AsNoTracking().OrderByDescending(x => x.StartsOn).ToListAsync(ct);
        var classSubjects = await db.ClassSubjects.AsNoTracking().Include(x => x.Class).Include(x => x.Subject).ToListAsync(ct);
        ViewBag.Years = new SelectList(years, "AcademicYearId", "Name");
        ViewBag.ClassSubjects = new SelectList(classSubjects.Select(x => new { x.ClassSubjectId, Label = $"{x.Class?.ClassName} · {x.Class?.Section} / {x.Subject?.Name}" }), "ClassSubjectId", "Label");
        ViewBag.IsManager = User.IsInRole("Admin") || User.IsInRole("Principal");
        return View(new ExamIndexViewModel { Exams = exams });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Principal")]
    public async Task<IActionResult> Create(CreateExamInput input, CancellationToken ct)
    {
        if (input.PassMarks > input.MaximumMarks) ModelState.AddModelError(nameof(input.PassMarks), "Pass marks cannot exceed maximum marks.");
        var classSubject = await db.ClassSubjects.Include(x => x.Subject).SingleOrDefaultAsync(x => x.ClassSubjectId == input.ClassSubjectId, ct);
        if (classSubject is null || !await db.AcademicYears.AnyAsync(x => x.AcademicYearId == input.AcademicYearId, ct))
            ModelState.AddModelError(string.Empty, "Choose a valid academic year and class subject.");
        if (!ModelState.IsValid || classSubject is null)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }
        var exam = new Exam { Name = input.Name.Trim(), AcademicYearId = input.AcademicYearId, ExamDate = input.ExamDate };
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Exams.Add(exam);
        await db.SaveChangesAsync(ct);
        db.ExamSubjects.Add(new ExamSubject { ExamId = exam.ExamId, ClassSubjectId = classSubject.ClassSubjectId, MaximumMarks = input.MaximumMarks, PassMarks = input.PassMarks });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        TempData["Success"] = "Exam and subject paper created.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Marks(int examSubjectId, CancellationToken ct)
    {
        var examSubject = await db.ExamSubjects.AsNoTracking().Include(x => x.Exam)!.ThenInclude(x => x!.AcademicYear)
            .Include(x => x.ClassSubject)!.ThenInclude(x => x!.Class)
            .Include(x => x.ClassSubject)!.ThenInclude(x => x!.Subject)
            .SingleOrDefaultAsync(x => x.ExamSubjectId == examSubjectId, ct);
        if (examSubject is null) return NotFound();
        if (!await CanManagePaperAsync(examSubject, ct)) return Forbid();
        var yearId = examSubject.Exam!.AcademicYearId;
        var classId = examSubject.ClassSubject!.ClassId;
        var enrollments = await db.Enrollments.AsNoTracking().Include(x => x.Student).Include(x => x.Marks)
            .Where(x => x.AcademicYearId == yearId && x.Status == EnrollmentStatus.Active && x.Section!.ClassId == classId)
            .OrderBy(x => x.RollNumber).ToListAsync(ct);
        return View(new MarksEntryViewModel
        {
            ExamSubjectId = examSubject.ExamSubjectId,
            ExamName = examSubject.Exam.Name,
            SubjectName = examSubject.ClassSubject.Subject?.Name ?? "Subject",
            ClassName = $"{examSubject.ClassSubject.Class?.ClassName} · {examSubject.ClassSubject.Class?.Section}",
            AcademicYearName = examSubject.Exam.AcademicYear?.Name ?? string.Empty,
            MaximumMarks = examSubject.MaximumMarks,
            PassMarks = examSubject.PassMarks,
            Rows = enrollments.Select(x => new MarkEntryRowViewModel
            {
                EnrollmentId = x.EnrollmentId,
                MarkId = x.Marks.SingleOrDefault(m => m.ExamSubjectId == examSubjectId)?.MarkId,
                StudentName = x.Student?.StudentName ?? "Student",
                RollNumber = x.RollNumber,
                MarksObtained = x.Marks.SingleOrDefault(m => m.ExamSubjectId == examSubjectId)?.MarksObtained
            }).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveMarks(MarksSubmission input, CancellationToken ct)
    {
        if (input.Rows is null || input.Rows.Count == 0 || input.Rows.Select(x => x.EnrollmentId).Distinct().Count() != input.Rows.Count)
        {
            TempData["Error"] = "The marks submission is empty or contains duplicate students. No marks were saved.";
            return RedirectToAction(nameof(Marks), new { examSubjectId = input.ExamSubjectId });
        }
        var paper = await db.ExamSubjects.Include(x => x.Exam).Include(x => x.ClassSubject).SingleOrDefaultAsync(x => x.ExamSubjectId == input.ExamSubjectId, ct);
        if (paper is null) return NotFound();
        if (!await CanManagePaperAsync(paper, ct)) return Forbid();
        var ids = input.Rows.Select(x => x.EnrollmentId).Distinct().ToArray();
        var enrollments = await db.Enrollments.Where(x => ids.Contains(x.EnrollmentId) && x.AcademicYearId == paper.Exam!.AcademicYearId && x.Status == EnrollmentStatus.Active && x.Section!.ClassId == paper.ClassSubject!.ClassId).ToDictionaryAsync(x => x.EnrollmentId, ct);
        if (enrollments.Count != ids.Length)
        {
            TempData["Error"] = "One or more students are not on this exam's active class roster. No marks were saved.";
            return RedirectToAction(nameof(Marks), new { examSubjectId = paper.ExamSubjectId });
        }
        foreach (var row in input.Rows)
        {
            if (row.MarksObtained is null || !enrollments.ContainsKey(row.EnrollmentId)) continue;
            if (row.MarksObtained < 0 || row.MarksObtained > paper.MaximumMarks)
            {
                TempData["Error"] = $"Marks must be between 0 and {paper.MaximumMarks}. No marks were saved.";
                return RedirectToAction(nameof(Marks), new { examSubjectId = paper.ExamSubjectId });
            }
        }
        foreach (var row in input.Rows)
        {
            if (row.MarksObtained is null || !enrollments.ContainsKey(row.EnrollmentId)) continue;
            var mark = await db.Marks.SingleOrDefaultAsync(x => x.ExamSubjectId == paper.ExamSubjectId && x.EnrollmentId == row.EnrollmentId, ct);
            if (mark is null)
                db.Marks.Add(new Mark { ExamSubjectId = paper.ExamSubjectId, EnrollmentId = row.EnrollmentId, MarksObtained = row.MarksObtained.Value, UpdatedAtUtc = DateTime.UtcNow, EnteredByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) });
            else { mark.MarksObtained = row.MarksObtained.Value; mark.UpdatedAtUtc = DateTime.UtcNow; mark.EnteredByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier); }
        }
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Marks saved. Existing marks were corrected in place.";
        return RedirectToAction(nameof(Marks), new { examSubjectId = paper.ExamSubjectId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMark(int examSubjectId, int enrollmentId, CancellationToken ct)
    {
        var paper = await db.ExamSubjects.Include(x => x.Exam).Include(x => x.ClassSubject)
            .SingleOrDefaultAsync(x => x.ExamSubjectId == examSubjectId, ct);
        if (paper is null) return NotFound();
        if (!await CanManagePaperAsync(paper, ct)) return Forbid();
        var mark = await db.Marks.SingleOrDefaultAsync(x => x.ExamSubjectId == examSubjectId && x.EnrollmentId == enrollmentId, ct);
        if (mark is null) return NotFound();
        db.Marks.Remove(mark);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "The selected mark was removed.";
        return RedirectToAction(nameof(Marks), new { examSubjectId });
    }

    public async Task<IActionResult> Report(int examSubjectId, CancellationToken ct)
    {
        var paper = await db.ExamSubjects.AsNoTracking().Include(x => x.Exam).Include(x => x.ClassSubject)!.ThenInclude(x => x!.Class).Include(x => x.ClassSubject)!.ThenInclude(x => x!.Subject).SingleOrDefaultAsync(x => x.ExamSubjectId == examSubjectId, ct);
        if (paper is null) return NotFound();
        if (!await CanManagePaperAsync(paper, ct)) return Forbid();
        var roster = await db.Enrollments.AsNoTracking().Include(x => x.Student).Include(x => x.Marks).Where(x => x.AcademicYearId == paper.Exam!.AcademicYearId && x.Status == EnrollmentStatus.Active && x.Section!.ClassId == paper.ClassSubject!.ClassId).OrderBy(x => x.RollNumber).ToListAsync(ct);
        var rows = roster.Select(x => new MarkEntryRowViewModel { EnrollmentId = x.EnrollmentId, StudentName = x.Student?.StudentName ?? "Student", RollNumber = x.RollNumber, MarksObtained = x.Marks.SingleOrDefault(m => m.ExamSubjectId == examSubjectId)?.MarksObtained }).ToList();
        var entered = rows.Where(x => x.MarksObtained is not null).ToArray();
        return View(new PerformanceReportViewModel
        {
            ExamName = paper.Exam?.Name ?? "Exam",
            SubjectName = paper.ClassSubject?.Subject?.Name ?? "Subject",
            ClassName = $"{paper.ClassSubject?.Class?.ClassName} · {paper.ClassSubject?.Class?.Section}",
            MaximumMarks = paper.MaximumMarks,
            PassMarks = paper.PassMarks,
            RosterCount = rows.Count,
            MarkedCount = entered.Length,
            PassedCount = entered.Count(x => x.MarksObtained >= paper.PassMarks),
            BelowPassCount = entered.Count(x => x.MarksObtained < paper.PassMarks),
            Average = entered.Length == 0 ? null : entered.Average(x => x.MarksObtained),
            Students = rows
        });
    }

    private async Task<int?> CurrentTeacherIdAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return await db.Users.Where(x => x.Id == userId).Select(x => x.TeacherId).SingleOrDefaultAsync(ct);
    }

    private async Task<bool> CanManagePaperAsync(ExamSubject paper, CancellationToken ct)
    {
        if (User.IsInRole("Admin") || User.IsInRole("Principal")) return true;
        if (!User.IsInRole("Teacher") || paper.Exam is null || paper.ClassSubject is null) return false;
        var teacherId = await CurrentTeacherIdAsync(ct);
        return teacherId is not null && await db.TeacherAssignments.AnyAsync(x => x.TeacherId == teacherId && x.ClassSubjectId == paper.ClassSubjectId && x.AcademicYearId == paper.Exam.AcademicYearId, ct);
    }
}
