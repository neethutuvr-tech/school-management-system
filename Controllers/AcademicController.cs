using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.ViewModels;

namespace SchoolManagement.Controllers;

[Authorize(Roles = "Admin,Principal")]
public sealed class AcademicController(SchoolDbContext db, UserManager<ApplicationUser> userManager) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var years = await db.AcademicYears.AsNoTracking().OrderByDescending(x => x.IsActive).ThenByDescending(x => x.StartsOn).ToListAsync(ct);
        var sections = await db.Sections.AsNoTracking().Include(x => x.Class).OrderBy(x => x.Class!.ClassName).ThenBy(x => x.Name).ToListAsync(ct);
        var enrollments = await db.Enrollments.AsNoTracking().Include(x => x.Student).Include(x => x.Section)!.ThenInclude(x => x!.Class).Include(x => x.AcademicYear).OrderByDescending(x => x.AcademicYear!.StartsOn).ThenBy(x => x.Section!.Name).ThenBy(x => x.RollNumber).Take(300).ToListAsync(ct);
        await LoadListsAsync(ct);
        return View(new AcademicOperationsViewModel
        {
            AcademicYears = years,
            Sections = sections,
            Enrollments = enrollments,
            ActiveEnrollmentCount = enrollments.Count(x => x.Status == EnrollmentStatus.Active)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateYear(AcademicYearInput input, CancellationToken ct)
    {
        if (input.EndsOn <= input.StartsOn) ModelState.AddModelError(nameof(input.EndsOn), "End date must be after the start date.");
        if (await db.AcademicYears.AnyAsync(x => x.Name == input.Name.Trim(), ct)) ModelState.AddModelError(nameof(input.Name), "This academic year already exists.");
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }
        if (input.IsActive) await db.AcademicYears.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false), ct);
        db.AcademicYears.Add(new AcademicYear { Name = input.Name.Trim(), StartsOn = input.StartsOn, EndsOn = input.EndsOn, IsActive = input.IsActive });
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Academic year saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ActivateYear(int id, CancellationToken ct)
    {
        var year = await db.AcademicYears.FindAsync([id], ct);
        if (year is null) return NotFound();
        await db.AcademicYears.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false), ct);
        year.IsActive = true;
        await db.SaveChangesAsync(ct);
        TempData["Success"] = $"{year.Name} is now the active academic year.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSection(SchoolSectionInput input, CancellationToken ct)
    {
        var schoolClass = await db.Classes.SingleOrDefaultAsync(x => x.ClassId == input.ClassId, ct);
        if (schoolClass is null) return NotFound();
        var name = input.Name.Trim();
        if (await db.Sections.AnyAsync(x => x.ClassId == input.ClassId && x.Name == name, ct))
        {
            TempData["Error"] = "That section already exists for this class.";
            return RedirectToAction(nameof(Index));
        }
        db.Sections.Add(new SchoolSection { ClassId = input.ClassId, Name = name, IsActive = true });
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Section added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Enroll(EnrollmentInput input, CancellationToken ct)
    {
        if (!await db.Students.AnyAsync(x => x.StudentId == input.StudentId && x.IsActive, ct) ||
            !await db.Sections.AnyAsync(x => x.SectionId == input.SectionId && x.IsActive, ct) ||
            !await db.AcademicYears.AnyAsync(x => x.AcademicYearId == input.AcademicYearId, ct))
        {
            TempData["Error"] = "Choose an active student, section and valid academic year.";
            return RedirectToAction(nameof(Index));
        }
        var targetSection = await db.Sections.Include(x => x.Class).SingleAsync(x => x.SectionId == input.SectionId, ct);
        var roll = input.RollNumber.Trim();
        if (await db.Enrollments.AnyAsync(x => x.SectionId == input.SectionId && x.AcademicYearId == input.AcademicYearId && x.RollNumber == roll && x.StudentId != input.StudentId, ct))
        {
            TempData["Error"] = "That roll number is already used in this section and year.";
            return RedirectToAction(nameof(Index));
        }
        var enrollment = await db.Enrollments.SingleOrDefaultAsync(x => x.StudentId == input.StudentId && x.AcademicYearId == input.AcademicYearId, ct);
        if (enrollment is not null && enrollment.SectionId != input.SectionId &&
            (await db.Attendance.AnyAsync(x => x.EnrollmentId == enrollment.EnrollmentId, ct) ||
             await db.Marks.AnyAsync(x => x.EnrollmentId == enrollment.EnrollmentId, ct)))
        {
            TempData["Error"] = "This enrollment already has marks or attendance. Its class cannot be changed without relabeling academic history.";
            return RedirectToAction(nameof(Index));
        }
        if (enrollment is null)
        {
            db.Enrollments.Add(new Enrollment { StudentId = input.StudentId, SectionId = input.SectionId, AcademicYearId = input.AcademicYearId, RollNumber = roll, Status = EnrollmentStatus.Active });
        }
        else
        {
            enrollment.SectionId = input.SectionId;
            enrollment.RollNumber = roll;
            enrollment.Status = EnrollmentStatus.Active;
        }
        var student = await db.Students.SingleAsync(x => x.StudentId == input.StudentId, ct);
        if (targetSection.Class is not null) student.ClassId = targetSection.ClassId;
        await db.SaveChangesAsync(ct);
        TempData["Success"] = enrollment is not null
            ? "Enrollment saved. Existing marks and attendance stay linked to the enrolled class."
            : "Enrollment saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ArchiveEnrollment(int id, CancellationToken ct)
    {
        var enrollment = await db.Enrollments.Include(x => x.Student).SingleOrDefaultAsync(x => x.EnrollmentId == id, ct);
        if (enrollment is null) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        enrollment.Status = EnrollmentStatus.Withdrawn;
        var hasOtherActiveEnrollment = await db.Enrollments.AnyAsync(x => x.StudentId == enrollment.StudentId && x.EnrollmentId != id && x.Status == EnrollmentStatus.Active, ct);
        if (enrollment.Student is not null) enrollment.Student.IsActive = hasOtherActiveEnrollment;
        var linkedUser = hasOtherActiveEnrollment ? null : await userManager.Users.SingleOrDefaultAsync(x => x.StudentId == enrollment.StudentId, ct);
        if (linkedUser is not null)
        {
            linkedUser.LockoutEnabled = true;
            linkedUser.LockoutEnd = DateTimeOffset.MaxValue;
            var result = await userManager.UpdateAsync(linkedUser);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                TempData["Error"] = "The student's sign-in could not be deactivated. No changes were saved.";
                return RedirectToAction(nameof(Index));
            }
            var stampResult = await userManager.UpdateSecurityStampAsync(linkedUser);
            if (!stampResult.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                TempData["Error"] = "The student's active session could not be invalidated. No changes were saved.";
                return RedirectToAction(nameof(Index));
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        TempData["Success"] = hasOtherActiveEnrollment
            ? "Enrollment archived; the student's other active enrollment and sign-in remain available."
            : "Enrollment archived; the student has no other active enrollment and sign-in is disabled. Academic history remains available.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BackfillLegacyRoster(int academicYearId, CancellationToken ct)
    {
        var year = await db.AcademicYears.SingleOrDefaultAsync(x => x.AcademicYearId == academicYearId, ct);
        if (year is null) return NotFound();
        var students = await db.Students.Where(x => x.IsActive).ToListAsync(ct);
        var sections = await db.Sections.ToListAsync(ct);
        var classes = await db.Classes.AsNoTracking().ToDictionaryAsync(x => x.ClassId, ct);
        var existing = await db.Enrollments.Where(x => x.AcademicYearId == academicYearId).Select(x => x.StudentId).ToListAsync(ct);
        var enrolledIds = existing.ToHashSet();
        var added = 0;
        foreach (var student in students.Where(x => !enrolledIds.Contains(x.StudentId)))
        {
            if (!classes.TryGetValue(student.ClassId, out var schoolClass)) continue;
            var section = sections.FirstOrDefault(x => x.ClassId == schoolClass.ClassId && x.Name == schoolClass.Section);
            if (section is null)
            {
                section = new SchoolSection { ClassId = schoolClass.ClassId, Name = schoolClass.Section, IsActive = true };
                db.Sections.Add(section);
                sections.Add(section);
                await db.SaveChangesAsync(ct);
            }
            db.Enrollments.Add(new Enrollment { StudentId = student.StudentId, SectionId = section.SectionId, AcademicYearId = academicYearId, RollNumber = $"S{student.StudentId}", Status = EnrollmentStatus.Active });
            added++;
        }
        await db.SaveChangesAsync(ct);
        TempData["Success"] = $"Added {added} active students from the legacy class roster to {year.Name}. Existing enrollments were left untouched.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadListsAsync(CancellationToken ct)
    {
        ViewBag.Classes = await db.Classes.AsNoTracking().OrderBy(x => x.ClassName).ThenBy(x => x.Section)
            .Select(x => new SelectListItem { Value = x.ClassId.ToString(), Text = $"{x.ClassName} · {x.Section}" }).ToListAsync(ct);
        ViewBag.Students = new SelectList(await db.Students.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.StudentName).ToListAsync(ct), "StudentId", "StudentName");
        ViewBag.Years = new SelectList(await db.AcademicYears.AsNoTracking().OrderByDescending(x => x.StartsOn).ToListAsync(ct), "AcademicYearId", "Name");
        ViewBag.Sections = await db.Sections.AsNoTracking().Include(x => x.Class).OrderBy(x => x.Class!.ClassName).ThenBy(x => x.Name)
            .Select(x => new SelectListItem { Value = x.SectionId.ToString(), Text = $"{x.Class!.ClassName} · {x.Name}" }).ToListAsync(ct);
    }
}
