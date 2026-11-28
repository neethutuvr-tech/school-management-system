
using Microsoft.AspNetCore.Identity;
using SchoolManagement.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.Services;

namespace SchoolManagement.Controllers
{
    [Authorize(Roles = "Admin,Principal")]
    public class TeachersController : Controller
    {
        private readonly SchoolDbContext _context;

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly PhotoStorageService _photos;

        public TeachersController(
     SchoolDbContext context,
     UserManager<ApplicationUser> userManager,
     PhotoStorageService photos)
        {
            _context = context;
            _userManager = userManager;
            _photos = photos;

        }

        // READ: Display teachers and search
        public async Task<IActionResult> Index(string? searchString)
        {
            var teachers = _context.Teachers
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                teachers = teachers.Where(t =>
                    t.TeacherName.Contains(searchString) ||
                    t.Email.Contains(searchString));
            }

            ViewBag.SearchString = searchString;

            return View(await teachers
                .OrderBy(t => t.TeacherName)
                .ToListAsync());
        }

        // DETAILS
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var teacher = await _context.Teachers
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TeacherId == id);

            if (teacher == null)
                return NotFound();

            return View(teacher);
        }

        // CREATE: Open form
        public IActionResult Create()
        {
            return View();
        }

        // CREATE: Save teacher
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Teacher teacher, IFormFile? teacherImage, CancellationToken cancellationToken)
        {
            teacher.TeacherName = teacher.TeacherName?.Trim() ?? string.Empty;
            teacher.Email = teacher.Email?.Trim() ?? string.Empty;
            if (await _context.Teachers.AnyAsync(
                t => t.Email == teacher.Email))
            {
                ModelState.AddModelError(
                    "Email", "This email is already registered.");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    teacher.ImagePath = await _photos.SaveAsync(teacherImage, "teachers", cancellationToken);
                }
                catch (InvalidDataException ex)
                {
                    ModelState.AddModelError(string.Empty, ex.Message);
                    return View(teacher);
                }

                _context.Teachers.Add(teacher);
                await _context.SaveChangesAsync();

                TempData["Success"] = "Teacher added successfully!";

                return RedirectToAction(nameof(Index));
            }

            return View(teacher);
        }

        // EDIT: Open form
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
                return NotFound();

            var teacher = await _context.Teachers.FindAsync(id);

            if (teacher == null)
                return NotFound();

            return View(teacher);
        }

        // EDIT: Update teacher
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Teacher teacher, IFormFile? teacherImage, CancellationToken cancellationToken)
        {
            if (id != teacher.TeacherId)
                return NotFound();

            var existingTeacher = await _context.Teachers.FindAsync(id);

            if (existingTeacher == null)
                return NotFound();

            teacher.ImagePath = existingTeacher.ImagePath;
            teacher.TeacherName = teacher.TeacherName?.Trim() ?? string.Empty;
            teacher.Email = teacher.Email?.Trim() ?? string.Empty;

            if (await _context.Teachers.AnyAsync(t =>
                t.Email == teacher.Email && t.TeacherId != id))
            {
                ModelState.AddModelError(
                    "Email", "This email is already registered.");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    existingTeacher.ImagePath = await _photos.SaveAsync(teacherImage, "teachers", cancellationToken)
                        ?? existingTeacher.ImagePath;
                }
                catch (InvalidDataException ex)
                {
                    ModelState.AddModelError(string.Empty, ex.Message);
                    teacher.ImagePath = existingTeacher.ImagePath;
                    return View(teacher);
                }

                existingTeacher.TeacherName = teacher.TeacherName;
                existingTeacher.Email = teacher.Email;
                existingTeacher.Phone = teacher.Phone;
                existingTeacher.Qualification = teacher.Qualification;

                await _context.SaveChangesAsync();

                TempData["Success"] = "Teacher updated successfully!";

                return RedirectToAction(nameof(Index));
            }

            return View(teacher);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetActive(int id, bool active)
        {
            var teacher = await _context.Teachers.FindAsync(id);
            if (teacher is null) return NotFound();

            await using var transaction = await _context.Database.BeginTransactionAsync();
            teacher.IsActive = active;
            var linkedUser = await _userManager.Users.SingleOrDefaultAsync(u => u.TeacherId == id);
            if (linkedUser is not null)
            {
                linkedUser.LockoutEnabled = !active;
                linkedUser.LockoutEnd = active ? null : DateTimeOffset.MaxValue;
                var result = await _userManager.UpdateAsync(linkedUser);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = "The teacher's account could not be updated. No changes were saved.";
                    return RedirectToAction(nameof(Index));
                }
                var stampResult = await _userManager.UpdateSecurityStampAsync(linkedUser);
                if (!stampResult.Succeeded)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = "The teacher's active session could not be invalidated. No changes were saved.";
                    return RedirectToAction(nameof(Index));
                }
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = active ? "Teacher account reactivated." : "Teacher and linked sign-in account deactivated.";
            return RedirectToAction(nameof(Index));
        }

        // DELETE: Confirmation
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
                return NotFound();

            var teacher = await _context.Teachers
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TeacherId == id);

            if (teacher == null)
                return NotFound();

            return View(teacher);
        }

        // DELETE: Remove teacher
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var teacher = await _context.Teachers.FindAsync(id);

            if (teacher == null)
                return NotFound();

            // Do not delete a teacher who has a linked login account.
            bool hasLogin = await _context.Users
                .AnyAsync(u => u.TeacherId == id);

            if (hasLogin)
            {
                TempData["Error"] =
                    "This teacher has a login account. Remove or reassign that account first.";

                return RedirectToAction(nameof(Index));
            }

            _context.Teachers.Remove(teacher);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Teacher deleted successfully!";

            return RedirectToAction(nameof(Index));
        }

        // CREATE TEACHER LOGIN: Open form
        [HttpGet]
        public async Task<IActionResult> CreateLogin(int id)
        {
            var teacher = await _context.Teachers
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TeacherId == id);

            if (teacher == null)
                return NotFound();

            if (!teacher.IsActive)
            {
                TempData["Error"] = "Reactivate this teacher before creating a sign-in account.";
                return RedirectToAction(nameof(Index));
            }

            bool alreadyLinked = await _userManager.Users
                .AnyAsync(u => u.TeacherId == id);

            if (alreadyLinked)
            {
                TempData["Error"] =
                    "This teacher already has a login account.";

                return RedirectToAction(nameof(Index));
            }

            var model = new CreateTeacherLoginViewModel
            {
                TeacherId = teacher.TeacherId,
                TeacherName = teacher.TeacherName,
                Email = teacher.Email
            };

            return View(model);
        }

        // CREATE TEACHER LOGIN: Save Identity account
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateLogin(
            CreateTeacherLoginViewModel model)
        {
            var teacher = await _context.Teachers
                .FirstOrDefaultAsync(t => t.TeacherId == model.TeacherId);

            if (teacher == null)
                return NotFound();

            if (!teacher.IsActive)
            {
                ModelState.AddModelError(string.Empty, "Reactivate this teacher before creating a sign-in account.");
                return View(model);
            }

            // Always use the email saved in the teacher profile.
            model.TeacherName = teacher.TeacherName;
            model.Email = teacher.Email;

            if (await _userManager.Users.AnyAsync(
                u => u.TeacherId == teacher.TeacherId))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "This teacher already has a login account.");
            }

            if (!ModelState.IsValid)
                return View(model);

            var user = new ApplicationUser
            {
                UserName = teacher.Email,
                Email = teacher.Email,
                TeacherId = teacher.TeacherId,
                EmailConfirmed = false
            };

            var createResult = await _userManager.CreateAsync(
                user, model.Password);

            if (!createResult.Succeeded)
            {
                foreach (var error in createResult.Errors)
                {
                    ModelState.AddModelError(
                        string.Empty, error.Description);
                }

                return View(model);
            }

            var roleResult = await _userManager.AddToRoleAsync(
                user, "Teacher");

            if (!roleResult.Succeeded)
            {
                // Roll back the account if role assignment fails.
                await _userManager.DeleteAsync(user);

                foreach (var error in roleResult.Errors)
                {
                    ModelState.AddModelError(
                        string.Empty, error.Description);
                }

                return View(model);
            }

            TempData["Success"] =
                "Teacher login account created successfully!";

            return RedirectToAction(nameof(Index));
        }

    }
}
