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
        private readonly StudentRegistrationService _registration;

        public StudentsController(SchoolDbContext context, PhotoStorageService photos, UserManager<ApplicationUser> userManager, StudentRegistrationService registration)
        {
            _context = context;
            _photos = photos;
            _userManager = userManager;
            _registration = registration;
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
        public async Task<IActionResult> Index(string? searchString, bool includeArchived = false, int page = 1)
        {
            var students = _context.Students
                .Include(s => s.Class)
                .AsNoTracking()
                .AsQueryable();

            if (!includeArchived) students = students.Where(s => s.IsActive);

            searchString = searchString?.Trim();
            if (!string.IsNullOrWhiteSpace(searchString))
            {
                students = students.Where(s =>
                    s.StudentName.Contains(searchString) ||
                    s.AdmissionNumber.Contains(searchString));
            }

            ViewBag.SearchString = searchString;
            ViewBag.IncludeArchived = includeArchived;
            const int pageSize = 25;
            var totalCount = await students.CountAsync();
            var pageCount = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            page = Math.Clamp(page, 1, pageCount);
            ViewBag.Page = page;
            ViewBag.PageCount = pageCount;
            ViewBag.TotalCount = totalCount;
            ViewBag.LinkedStudentIds = (await _context.Users.AsNoTracking().Where(u => u.StudentId != null).Select(u => u.StudentId!.Value).ToListAsync()).ToHashSet();

            return View(await students
                .OrderBy(s => s.StudentName)
                .ThenBy(s => s.StudentId)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync());
        }

        // DETAILS: View one student
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var student = await _context.Students.AsNoTracking().Include(s => s.Class)
                .FirstOrDefaultAsync(s => s.StudentId == id);

            if (student == null)
                return NotFound();

            var enrollments = await _context.Enrollments.AsNoTracking()
                .Include(x => x.Section)!.ThenInclude(x => x!.Class)
                .Include(x => x.AcademicYear)
                .Include(x => x.Attendance)
                .Include(x => x.Marks).ThenInclude(x => x.ExamSubject)!.ThenInclude(x => x!.Exam)
                .Include(x => x.Marks).ThenInclude(x => x.ExamSubject)!.ThenInclude(x => x!.ClassSubject)!.ThenInclude(x => x!.Subject)
                .Where(x => x.StudentId == id)
                .OrderByDescending(x => x.AcademicYear!.StartsOn)
                .ToListAsync();
            ViewBag.HasLogin = await _userManager.Users.AnyAsync(x => x.StudentId == id);

            return View(new StudentDetailsViewModel { Student = student, Enrollments = enrollments });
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
            student.AdmissionNumber = student.AdmissionNumber?.Trim().ToUpperInvariant() ?? string.Empty;
            if (!await _context.Classes.AnyAsync(
                c => c.ClassId == student.ClassId))
            {
                ModelState.AddModelError(
                    "ClassId", "Please select a valid class.");
            }

            if (await _context.Students.AnyAsync(
                s => s.AdmissionNumber.ToUpper() == student.AdmissionNumber))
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

                    await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                    _context.Students.Add(student);
                    await _context.SaveChangesAsync(cancellationToken);
                    await EnsureCurrentEnrollmentAsync(student, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);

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
            student.AdmissionNumber = student.AdmissionNumber?.Trim().ToUpperInvariant() ?? string.Empty;
            student.ImagePath = existingStudent.ImagePath;

            if (!await _context.Classes.AnyAsync(
                c => c.ClassId == student.ClassId))
            {
                ModelState.AddModelError(
                    "ClassId", "Please select a valid class.");
            }

            if (await _context.Students.AnyAsync(
                s => s.AdmissionNumber.ToUpper() == student.AdmissionNumber &&
                     s.StudentId != id))
            {
                ModelState.AddModelError(
                    "AdmissionNumber",
                    "This admission number already exists.");
            }

            var activeYearId = await _context.AcademicYears.Where(x => x.IsActive).Select(x => (int?)x.AcademicYearId).SingleOrDefaultAsync(cancellationToken);
            if (activeYearId is int yearId && student.ClassId != existingStudent.ClassId &&
                await _context.Enrollments.AnyAsync(x => x.StudentId == id && x.AcademicYearId == yearId && x.Status == EnrollmentStatus.Active, cancellationToken))
                ModelState.AddModelError(nameof(student.ClassId), "Transfer this student through Academic setup so the current roster remains consistent.");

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

                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                await _context.SaveChangesAsync(cancellationToken);
                await EnsureCurrentEnrollmentAsync(existingStudent, cancellationToken);
                await transaction.CommitAsync(cancellationToken);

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

            await using var transaction = await _context.Database.BeginTransactionAsync();
            var user = new ApplicationUser { UserName = $"student-{student.StudentId}", StudentId = student.StudentId, EmailConfirmed = false };
            var createResult = await _userManager.CreateAsync(user, model.Password);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync();
                foreach (var error in createResult.Errors) ModelState.AddModelError(string.Empty, error.Description);
                return View(model);
            }
            var roleResult = await _userManager.AddToRoleAsync(user, "Student");
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync();
                foreach (var error in roleResult.Errors) ModelState.AddModelError(string.Empty, error.Description);
                return View(model);
            }
            await transaction.CommitAsync();
            TempData["Success"] = "Student sign-in created. Share the admission number and initial password securely with the student or guardian.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateRegistrationCode(int id, CancellationToken ct)
        {
            var result = await _registration.IssueCodeAsync(id, ct);
            if (!result.Succeeded)
            {
                TempData["Error"] = result.Error;
                return RedirectToAction(nameof(Details), new { id });
            }

            var student = await _context.Students.AsNoTracking().SingleOrDefaultAsync(x => x.StudentId == id, ct);
            if (student is null) return NotFound();
            ViewBag.RegistrationCode = result.Code;
            ViewBag.ExpiresAt = result.ExpiresAt;
            return View("RegistrationCode", student);
        }

        private async Task EnsureCurrentEnrollmentAsync(Student student, CancellationToken cancellationToken = default)
        {
            var year = await _context.AcademicYears.SingleOrDefaultAsync(x => x.IsActive, cancellationToken);
            if (year is null) return;

            // A profile edit must never move an already-enrolled student or
            // relabel historical marks and attendance. Transfers use Academic.Enroll.
            if (await _context.Enrollments.AnyAsync(x => x.StudentId == student.StudentId && x.AcademicYearId == year.AcademicYearId, cancellationToken))
                return;

            var schoolClass = await _context.Classes.SingleOrDefaultAsync(x => x.ClassId == student.ClassId, cancellationToken);
            if (schoolClass is null) return;

            var section = await _context.Sections.SingleOrDefaultAsync(x => x.ClassId == schoolClass.ClassId && x.Name == schoolClass.Section, cancellationToken);
            if (section is null)
            {
                section = new SchoolSection { ClassId = schoolClass.ClassId, Name = schoolClass.Section, IsActive = true };
                _context.Sections.Add(section);
                await _context.SaveChangesAsync(cancellationToken);
            }

            var enrollment = await _context.Enrollments.SingleOrDefaultAsync(x => x.StudentId == student.StudentId && x.AcademicYearId == year.AcademicYearId, cancellationToken);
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
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
