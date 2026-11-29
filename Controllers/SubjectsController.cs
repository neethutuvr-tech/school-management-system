using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.ViewModels;

namespace SchoolManagement.Controllers;

[Authorize(Roles = "Admin,Principal")]
public sealed class SubjectsController(SchoolDbContext db) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var subjects = await db.Subjects.AsNoTracking().Include(x => x.ClassSubjects).ThenInclude(x => x.Class)
            .Include(x => x.ClassSubjects).ThenInclude(x => x.TeacherAssignments).ThenInclude(x => x.Teacher)
            .Include(x => x.ClassSubjects).ThenInclude(x => x.TeacherAssignments).ThenInclude(x => x.AcademicYear)
            .OrderBy(x => x.Name).ToListAsync(ct);
        var classes = await db.Classes.AsNoTracking().OrderBy(x => x.ClassName).ThenBy(x => x.Section)
            .Select(x => new SelectListItem { Value = x.ClassId.ToString(), Text = $"{x.ClassName} · {x.Section}" }).ToListAsync(ct);
        var classSubjects = await db.ClassSubjects.AsNoTracking().Include(x => x.Class).Include(x => x.Subject)
            .Select(x => new SelectListItem { Value = x.ClassSubjectId.ToString(), Text = $"{x.Class!.ClassName} · {x.Class.Section} / {x.Subject!.Name}" }).ToListAsync(ct);
        ViewBag.Classes = classes;
        ViewBag.Subjects = new SelectList(await db.Subjects.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync(ct), "SubjectId", "Name");
        ViewBag.ClassSubjects = classSubjects;
        ViewBag.Teachers = new SelectList(await db.Teachers.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.TeacherName).ToListAsync(ct), "TeacherId", "TeacherName");
        ViewBag.Years = new SelectList(await db.AcademicYears.AsNoTracking().OrderByDescending(x => x.StartsOn).ToListAsync(ct), "AcademicYearId", "Name");
        return View(subjects);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(SubjectInput input, CancellationToken ct)
    {
        var code = input.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        input.Name = input.Name?.Trim() ?? string.Empty;
        if (await db.Subjects.AnyAsync(x => x.Code == code, ct)) ModelState.AddModelError(nameof(input.Code), "That subject code already exists.");
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }
        db.Subjects.Add(new Subject { Code = code, Name = input.Name.Trim(), IsActive = true });
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Subject created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var subject = await db.Subjects.AsNoTracking().SingleOrDefaultAsync(x => x.SubjectId == id, ct);
        if (subject is null) return NotFound();
        ViewBag.SubjectId = id;
        return View(new SubjectInput { Code = subject.Code, Name = subject.Name });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, SubjectInput input, CancellationToken ct)
    {
        var subject = await db.Subjects.SingleOrDefaultAsync(x => x.SubjectId == id, ct);
        if (subject is null) return NotFound();
        var code = input.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        input.Name = input.Name?.Trim() ?? string.Empty;
        if (await db.Subjects.AnyAsync(x => x.SubjectId != id && x.Code == code, ct))
            ModelState.AddModelError(nameof(input.Code), "That subject code already exists.");
        if (!ModelState.IsValid)
        {
            ViewBag.SubjectId = id;
            return View(input);
        }
        subject.Code = code;
        subject.Name = input.Name.Trim();
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Subject updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var subject = await db.Subjects.AsNoTracking().SingleOrDefaultAsync(x => x.SubjectId == id, ct);
        return subject is null ? NotFound() : View(subject);
    }

    [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken ct)
    {
        var subject = await db.Subjects.SingleOrDefaultAsync(x => x.SubjectId == id, ct);
        if (subject is null) return NotFound();
        if (await db.ClassSubjects.AnyAsync(x => x.SubjectId == id, ct))
        {
            TempData["Error"] = "This subject is mapped to a class. Deactivate it to preserve academic history.";
            return RedirectToAction(nameof(Index));
        }
        db.Subjects.Remove(subject);
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Subject deleted.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddToClass(ClassSubjectInput input, CancellationToken ct)
    {
        if (!await db.Classes.AnyAsync(x => x.ClassId == input.ClassId, ct) || !await db.Subjects.AnyAsync(x => x.SubjectId == input.SubjectId && x.IsActive, ct))
        {
            TempData["Error"] = "Choose a valid class and active subject.";
            return RedirectToAction(nameof(Index));
        }
        if (await db.ClassSubjects.AnyAsync(x => x.ClassId == input.ClassId && x.SubjectId == input.SubjectId, ct))
        {
            TempData["Error"] = "This subject is already mapped to the class.";
            return RedirectToAction(nameof(Index));
        }
        db.ClassSubjects.Add(new ClassSubject { ClassId = input.ClassId, SubjectId = input.SubjectId });
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Subject mapped to class.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignTeacher(TeacherAssignmentInput input, CancellationToken ct)
    {
        if (!await db.Teachers.AnyAsync(x => x.TeacherId == input.TeacherId && x.IsActive, ct) ||
            !await db.ClassSubjects.AnyAsync(x => x.ClassSubjectId == input.ClassSubjectId, ct) ||
            !await db.AcademicYears.AnyAsync(x => x.AcademicYearId == input.AcademicYearId, ct))
        {
            TempData["Error"] = "Choose an active teacher, class subject and academic year.";
            return RedirectToAction(nameof(Index));
        }
        if (await db.TeacherAssignments.AnyAsync(x => x.TeacherId == input.TeacherId && x.ClassSubjectId == input.ClassSubjectId && x.AcademicYearId == input.AcademicYearId, ct))
        {
            TempData["Error"] = "This teaching assignment already exists.";
            return RedirectToAction(nameof(Index));
        }
        db.TeacherAssignments.Add(new TeacherAssignment { TeacherId = input.TeacherId, ClassSubjectId = input.ClassSubjectId, AcademicYearId = input.AcademicYearId });
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Teacher assignment saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(int id, bool active, CancellationToken ct)
    {
        var subject = await db.Subjects.FindAsync([id], ct);
        if (subject is null) return NotFound();
        subject.IsActive = active;
        await db.SaveChangesAsync(ct);
        TempData["Success"] = active ? "Subject reactivated." : "Subject deactivated. Historical exams and marks were retained.";
        return RedirectToAction(nameof(Index));
    }
}
