using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.Services;
using SchoolManagement.ViewModels;

namespace SchoolManagement.Controllers
{
    [Authorize(Roles = "Admin,Principal")]
    public class StudentsController : Controller
    {
        private readonly SchoolDbContext _context;
        private readonly PhotoStorageService _photos;
        private readonly UserManager<ApplicationUser> _userManager;

        public StudentsController(SchoolDbContext context, PhotoStorageService photos, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _photos = photos;
            _userManager = userManager;
        }

        // Load classes into dropdown
        private async Task LoadClasses(int? selectedId = null)
        {
            ViewBag.ClassId = await _context.Classes
                .OrderBy(c => c.ClassName)
                .ThenBy(c => c.Section)
                .Select(c => new SelectListItem 
                {
                    Value = c.ClassId.ToString(),
                    Text = c.ClassName + " - " + c.Section,
                    Selected = c.ClassId == selectedId
                })
                .ToListAsync();
        }

        // READ: Display all students and search
        public async Task<IActionResult> Index(string? searchString, bool includeArchived = false)
        {
            var students = _context.Students
                .Include(s => s.Class)
                .AsNoTracking()
                .AsQueryable();

            if (!includeArchived) students = students.Where(s => s.IsActive);

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                students = students.Where(s =>
                    s.StudentName.Contains(searchString) ||
                    s.AdmissionNumber.Contains(searchString));
            }

            ViewBag.SearchString = searchString;
            ViewBag.IncludeArchived = includeArchived;
            ViewBag.LinkedStudentIds = (await _context.Users.AsNoTracking().Where(u => u.StudentId != null).Select(u => u.StudentId!.Value).ToListAsync()).ToHashSet();

            return View(await students
                .OrderBy(s => s.StudentName)
                .ToListAsync());
        }

        // DETAILS: View one student
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var student = await _context.Students
                .Include(s => s.Class)
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.StudentId == id);

            if (student == null)
                return NotFound();

            return View(student);
        }

        // CREATE: Open form
        public async Task<IActionResult> Create()
        {
            await LoadClasses();
            return View();
        }

        // CREATE: Save student
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Student student, IFormFile? studentImage, CancellationToken cancellationToken)
        {
            student.StudentName = student.StudentName?.Trim() ?? string.Empty;
            student.AdmissionNumber = student.AdmissionNumber?.Trim() ?? string.Empty;
            if (!await _context.Classes.AnyAsync(
                c => c.ClassId == student.ClassId))
            {
                ModelState.AddModelError(
                    "ClassId", "Please select a valid class.");
            }

            if (await _context.Students.AnyAsync(
                s => s.AdmissionNumber == student.AdmissionNumber))
            {
                ModelState.AddModelError(
                    "AdmissionNumber",
                    "This admission number already exists.");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    student.ImagePath = await _photos.SaveAsync(studentImage, "students", cancellationToken);
                }
                catch (InvalidDataException ex)
                {
                    ModelState.AddModelError(string.Empty, ex.Message);
                    await LoadClasses(student.ClassId);
                    return View(student);
                }

                _context.Students.Add(student);
                await _context.SaveChangesAsync();
                await EnsureCurrentEnrollmentAsync(student);

                TempData["Success"] = "Student added successfully!";

                return RedirectToAction(nameof(Index));
            }

            await LoadClasses(student.ClassId);
            return View(student);
        }

        // EDIT: Open form
        [HttpGet]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
                return NotFound();

            var student = await _context.Students
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.StudentId == id);

            if (student == null)
                return NotFound();

            var classes = await _context.Classes
                .OrderBy(c => c.ClassName)
                .ThenBy(c => c.Section)
                .Select(c => new SelectListItem
                {
                    Value = c.ClassId.ToString(),
                    Text = c.ClassName + " - " + c.Section
                })
                .ToListAsync();

            ViewBag.ClassId = new SelectList(
                classes,
                "Value",
                "Text",
                student.ClassId.ToString());

            return View(student);
        }

        // EDIT: Update student
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id, Student student, IFormFile? studentImage, CancellationToken cancellationToken)
        {
            if (id != student.StudentId)
                return NotFound();

            var existingStudent = await _context.Students.FindAsync(id);

            if (existingStudent == null)
                return NotFound();

            student.StudentName = student.StudentName?.Trim() ?? string.Empty;
            student.AdmissionNumber = student.AdmissionNumber?.Trim() ?? string.Empty;
            student.ImagePath = existingStudent.ImagePath;

            if (!await _context.Classes.AnyAsync(
                c => c.ClassId == student.ClassId))
            {
                ModelState.AddModelError(
                    "ClassId", "Please select a valid class.");
            }

            if (await _context.Students.AnyAsync(
                s => s.AdmissionNumber == student.AdmissionNumber &&
                     s.StudentId != id))
            {
                ModelState.AddModelError(
                    "AdmissionNumber",
                    "This admission number already exists.");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    existingStudent.ImagePath = await _photos.SaveAsync(studentImage, "students", cancellationToken)
                        ?? existingStudent.ImagePath;
                }
                catch (InvalidDataException ex)
                {
                    ModelState.AddModelError(string.Empty, ex.Message);
                    await LoadClasses(student.ClassId);
                    return View(student);
                }

                existingStudent.StudentName = student.StudentName;
                existingStudent.AdmissionNumber = student.AdmissionNumber;
                existingStudent.Age = student.Age;
                existingStudent.Gender = student.Gender;
                existingStudent.ClassId = student.ClassId;

                await _context.SaveChangesAsync();
                await EnsureCurrentEnrollmentAsync(existingStudent);

                TempData["Success"] = "Student updated successfully!";

                return RedirectToAction(nameof(Index));
            }

            await LoadClasses(student.ClassId);
            return View(student);
        }

        // DELETE: Confirmation page
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
                return NotFound();

            var student = await _context.Students
                .Include(s => s.Class)
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.StudentId == id);

            if (student == null)
                return NotFound();

            return View(student);
        }

        // DELETE: Remove student
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var student = await _context.Students.Include(s => s.Enrollments).FirstOrDefaultAsync(s => s.StudentId == id);

            if (student != null)
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                student.IsActive = false;
                foreach (var enrollment in student.Enrollments.Where(e => e.Status == EnrollmentStatus.Active))
                    enrollment.Status = EnrollmentStatus.Withdrawn;
                var linkedUser = await _userManager.Users.SingleOrDefaultAsync(u => u.StudentId == id);
                if (linkedUser is not null)
                {
                    linkedUser.LockoutEnabled = true;
                    linkedUser.LockoutEnd = DateTimeOffset.MaxValue;
                    var result = await _userManager.UpdateAsync(linkedUser);
                    if (!result.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        TempData["Error"] = "The student's sign-in could not be deactivated. No changes were saved.";
                        return RedirectToAction(nameof(Index));
                    }
                    var stampResult = await _userManager.UpdateSecurityStampAsync(linkedUser);
                    if (!stampResult.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        TempData["Error"] = "The student's active session could not be invalidated. No changes were saved.";
                        return RedirectToAction(nameof(Index));
                    }
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                TempData["Success"] = "Student archived. Academic history has been retained.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Restore(int id)
        {
            var student = await _context.Students.FindAsync(id);
            if (student is null) return NotFound();
            await using var transaction = await _context.Database.BeginTransactionAsync();
            student.IsActive = true;
            var linkedUser = await _userManager.Users.SingleOrDefaultAsync(u => u.StudentId == id);
            if (linkedUser is not null)
            {
                linkedUser.LockoutEnabled = false;
                linkedUser.LockoutEnd = null;
                var result = await _userManager.UpdateAsync(linkedUser);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = "The student's sign-in could not be restored.";
                    return RedirectToAction(nameof(Index), new { includeArchived = true });
                }
                var stampResult = await _userManager.UpdateSecurityStampAsync(linkedUser);
                if (!stampResult.Succeeded)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = "The student's active session could not be invalidated.";
                    return RedirectToAction(nameof(Index), new { includeArchived = true });
                }
            }
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = "Student record restored. Create or restore an enrollment to place the student in a current section.";
            return RedirectToAction(nameof(Index), new { includeArchived = true });
        }

        [HttpGet]
        public async Task<IActionResult> CreateLogin(int id)
        {
            var student = await _context.Students.AsNoTracking().SingleOrDefaultAsync(x => x.StudentId == id);
            if (student is null) return NotFound();
            if (!student.IsActive) return Forbid();
            if (await _userManager.Users.AnyAsync(u => u.StudentId == id))
            {
                TempData["Error"] = "This student already has a sign-in account.";
                return RedirectToAction(nameof(Index));
            }
            return View(new CreateStudentLoginViewModel { StudentId = student.StudentId, StudentName = student.StudentName, AdmissionNumber = student.AdmissionNumber });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateLogin(CreateStudentLoginViewModel model)
        {
            var student = await _context.Students.SingleOrDefaultAsync(x => x.StudentId == model.StudentId);
            if (student is null) return NotFound();
            if (!student.IsActive) return Forbid();
            model.StudentName = student.StudentName;
            model.AdmissionNumber = student.AdmissionNumber;
            if (await _userManager.Users.AnyAsync(u => u.StudentId == student.StudentId || u.UserName == student.AdmissionNumber))
                ModelState.AddModelError(string.Empty, "This student already has a sign-in account or admission number in use.");
            if (!ModelState.IsValid) return View(model);

            var user = new ApplicationUser { UserName = $"student-{student.StudentId}", StudentId = student.StudentId, EmailConfirmed = false };
            var createResult = await _userManager.CreateAsync(user, model.Password);
            if (!createResult.Succeeded)
            {
                foreach (var error in createResult.Errors) ModelState.AddModelError(string.Empty, error.Description);
                return View(model);
            }
            var roleResult = await _userManager.AddToRoleAsync(user, "Student");
            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                foreach (var error in roleResult.Errors) ModelState.AddModelError(string.Empty, error.Description);
                return View(model);
            }
            TempData["Success"] = "Student sign-in created. Share the admission number and initial password securely with the student or guardian.";
            return RedirectToAction(nameof(Index));
        }

        private async Task EnsureCurrentEnrollmentAsync(Student student)
        {
            var year = await _context.AcademicYears.SingleOrDefaultAsync(x => x.IsActive);
            if (year is null) return;

            var schoolClass = await _context.Classes.SingleOrDefaultAsync(x => x.ClassId == student.ClassId);
            if (schoolClass is null) return;

            var section = await _context.Sections.SingleOrDefaultAsync(x => x.ClassId == schoolClass.ClassId);
            if (section is null)
            {
                section = new SchoolSection { ClassId = schoolClass.ClassId, Name = schoolClass.Section, IsActive = true };
                _context.Sections.Add(section);
                await _context.SaveChangesAsync();
            }

            var enrollment = await _context.Enrollments.SingleOrDefaultAsync(x => x.StudentId == student.StudentId && x.AcademicYearId == year.AcademicYearId);
            if (enrollment is null)
            {
                enrollment = new Enrollment
                {
                    StudentId = student.StudentId,
                    SectionId = section.SectionId,
                    AcademicYearId = year.AcademicYearId,
                    RollNumber = $"S{student.StudentId}",
                    Status = EnrollmentStatus.Active
                };
                _context.Enrollments.Add(enrollment);
            }
            else
            {
                enrollment.SectionId = section.SectionId;
                enrollment.Status = EnrollmentStatus.Active;
            }
            await _context.SaveChangesAsync();
        }
    }
}
