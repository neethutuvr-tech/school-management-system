using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.ViewModels;

namespace SchoolManagement.Controllers;

[Authorize(Roles = "Admin,Principal,Teacher")]
public sealed class AttendanceController(SchoolDbContext db) : Controller
{
    public async Task<IActionResult> Index(int? sectionId, int? academicYearId, DateOnly? date, CancellationToken ct)
    {
        var years = await db.AcademicYears.AsNoTracking().OrderByDescending(x => x.StartsOn).ToListAsync(ct);
        var yearId = academicYearId ?? years.FirstOrDefault(x => x.IsActive)?.AcademicYearId ?? years.FirstOrDefault()?.AcademicYearId ?? 0;
        var sectionQuery = db.Sections.AsNoTracking().Include(x => x.Class).AsQueryable();
        if (User.IsInRole("Teacher"))
        {
            var teacherId = await CurrentTeacherIdAsync(ct);
            if (teacherId is null) return Forbid();
            sectionQuery = sectionQuery.Where(s => db.TeacherAssignments.Any(a => a.TeacherId == teacherId && a.AcademicYearId == yearId && a.ClassSubject!.ClassId == s.ClassId));
        }
        var sections = await sectionQuery.OrderBy(x => x.Class!.ClassName).ThenBy(x => x.Name).ToListAsync(ct);
        var selectedSectionId = sectionId ?? sections.FirstOrDefault()?.SectionId ?? 0;
        if (sectionId.HasValue && sections.All(x => x.SectionId != sectionId.Value)) return Forbid();
        var targetDate = date ?? DateOnly.FromDateTime(DateTime.Today);
        var roster = await db.Enrollments.AsNoTracking()
            .Where(x => x.AcademicYearId == yearId && x.SectionId == selectedSectionId && x.Status == EnrollmentStatus.Active)
            .Include(x => x.Student).OrderBy(x => x.RollNumber).ToListAsync(ct);
        var enrollmentIds = roster.Select(x => x.EnrollmentId).ToArray();
        var saved = await db.Attendance.AsNoTracking().Where(x => enrollmentIds.Contains(x.EnrollmentId) && x.Date == targetDate).ToDictionaryAsync(x => x.EnrollmentId, ct);

        ViewBag.Years = new SelectList(years, "AcademicYearId", "Name", yearId);
        ViewBag.Sections = new SelectList(sections.Select(x => new { x.SectionId, Label = $"{x.Class?.ClassName} · {x.Name}" }), "SectionId", "Label", selectedSectionId);
        return View(new AttendanceEntryViewModel
        {
            SectionId = selectedSectionId,
            AcademicYearId = yearId,
            Date = targetDate,
            Rows = roster.Select(x => new AttendanceEntryRowViewModel
            {
                EnrollmentId = x.EnrollmentId,
                AttendanceRecordId = saved.TryGetValue(x.EnrollmentId, out var savedRecord) ? savedRecord.AttendanceRecordId : null,
                StudentName = x.Student?.StudentName ?? "Student",
                AdmissionNumber = x.Student?.AdmissionNumber ?? string.Empty,
                RollNumber = x.RollNumber,
                Status = saved.TryGetValue(x.EnrollmentId, out var record) ? record.Status : AttendanceStatus.Present,
                Note = saved.TryGetValue(x.EnrollmentId, out record) ? record.Note : null
            }).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(AttendanceSubmission input, CancellationToken ct)
    {
        if (!ModelState.IsValid || input.Date > DateOnly.FromDateTime(DateTime.Today) || input.Rows is null || input.Rows.Count == 0 || input.Rows.Select(x => x.EnrollmentId).Distinct().Count() != input.Rows.Count)
        {
            TempData["Error"] = "Choose a valid date and section before saving attendance.";
            return RedirectToAction(nameof(Index), new { input.SectionId, input.AcademicYearId, date = input.Date });
        }
        if (User.IsInRole("Teacher"))
        {
            var teacherId = await CurrentTeacherIdAsync(ct);
            if (teacherId is null || !await db.TeacherAssignments.AnyAsync(a => a.TeacherId == teacherId && a.AcademicYearId == input.AcademicYearId && a.ClassSubject!.ClassId == db.Sections.Where(s => s.SectionId == input.SectionId).Select(s => s.ClassId).FirstOrDefault(), ct)) return Forbid();
        }
        var roster = await db.Enrollments.Where(x => x.AcademicYearId == input.AcademicYearId && x.SectionId == input.SectionId && x.Status == EnrollmentStatus.Active).ToDictionaryAsync(x => x.EnrollmentId, ct);
        if (input.Rows.Any(row => !roster.ContainsKey(row.EnrollmentId) || !Enum.IsDefined(row.Status)))
        {
            TempData["Error"] = "The attendance form contains a student or status outside the selected roster. No changes were saved.";
            return RedirectToAction(nameof(Index), new { input.SectionId, input.AcademicYearId, date = input.Date });
        }
        foreach (var row in input.Rows)
        {
            if (!roster.TryGetValue(row.EnrollmentId, out var enrollment)) continue;
            var record = await db.Attendance.SingleOrDefaultAsync(x => x.EnrollmentId == enrollment.EnrollmentId && x.Date == input.Date, ct);
            if (record is null)
            {
                db.Attendance.Add(new AttendanceRecord { EnrollmentId = enrollment.EnrollmentId, Date = input.Date, Status = row.Status, Note = row.Note?.Trim(), MarkedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) });
            }
            else
            {
                record.Status = row.Status;
                record.Note = row.Note?.Trim();
                record.MarkedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            }
        }
        await db.SaveChangesAsync(ct);
        TempData["Success"] = $"Attendance saved for {input.Rows.Count} roster entries. Existing entries for this date were corrected.";
        return RedirectToAction(nameof(Index), new { input.SectionId, input.AcademicYearId, date = input.Date });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var record = await db.Attendance.Include(x => x.Enrollment)!.ThenInclude(x => x!.Section)
            .SingleOrDefaultAsync(x => x.AttendanceRecordId == id, ct);
        if (record is null || record.Enrollment is null || record.Enrollment.Section is null) return NotFound();
        if (User.IsInRole("Teacher"))
        {
            var teacherId = await CurrentTeacherIdAsync(ct);
            var authorized = teacherId is not null && await db.TeacherAssignments.AnyAsync(a =>
                a.TeacherId == teacherId && a.AcademicYearId == record.Enrollment.AcademicYearId &&
                a.ClassSubject!.ClassId == record.Enrollment.Section.ClassId, ct);
            if (!authorized) return Forbid();
        }
        var sectionId = record.Enrollment.SectionId;
        var academicYearId = record.Enrollment.AcademicYearId;
        var date = record.Date;
        db.Attendance.Remove(record);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "The selected attendance record was removed.";
        return RedirectToAction(nameof(Index), new { sectionId, academicYearId, date });
    }

    private async Task<int?> CurrentTeacherIdAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return await db.Users.Where(x => x.Id == userId).Select(x => x.TeacherId).SingleOrDefaultAsync(ct);
    }
}
