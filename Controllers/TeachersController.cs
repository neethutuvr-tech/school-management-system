
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using System.Text;
using System.Text.Encodings.Web;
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
        private readonly IEmailSender _emailSender;
        private readonly ILogger<TeachersController> _logger;

        public TeachersController(
     SchoolDbContext context,
     UserManager<ApplicationUser> userManager,
     PhotoStorageService photos,
     IEmailSender emailSender,
     ILogger<TeachersController> logger)
        {
            _context = context;
            _userManager = userManager;
            _photos = photos;
            _emailSender = emailSender;
            _logger = logger;

        }

        // READ: Display teachers and search
        public async Task<IActionResult> Index(string? searchString, int page = 1)
        {
            var teachers = _context.Teachers
                .AsNoTracking()
                .AsQueryable();

            searchString = searchString?.Trim();
            if (!string.IsNullOrWhiteSpace(searchString))
            {
                teachers = teachers.Where(t =>
                    t.TeacherName.Contains(searchString) ||
                    t.Email.Contains(searchString));
            }

            ViewBag.SearchString = searchString;
            const int pageSize = 25;
            var totalCount = await teachers.CountAsync();
            var pageCount = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            page = Math.Clamp(page, 1, pageCount);
            ViewBag.Page = page;
            ViewBag.PageCount = pageCount;
            ViewBag.TotalCount = totalCount;

            return View(await teachers
                .OrderBy(t => t.TeacherName)
                .ThenBy(t => t.TeacherId)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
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
            teacher.Email = teacher.Email?.Trim().ToLowerInvariant() ?? string.Empty;
            if (await _context.Teachers.AnyAsync(
                t => t.Email.ToUpper() == teacher.Email.ToUpper()))
            {
                ModelState.AddModelError(
                    "Email", "This email is already registered.");
            }
            if (await _userManager.Users.AnyAsync(u => u.Email != null && u.Email.ToUpper() == teacher.Email.ToUpper()))
                ModelState.AddModelError("Email", "This email is already used by a sign-in account.");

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
            teacher.Email = teacher.Email?.Trim().ToLowerInvariant() ?? string.Empty;

            if (await _context.Teachers.AnyAsync(t =>
                t.Email.ToUpper() == teacher.Email.ToUpper() && t.TeacherId != id))
            {
                ModelState.AddModelError(
                    "Email", "This email is already registered.");
            }
            if (await _userManager.Users.AnyAsync(u => u.Email != null && u.Email.ToUpper() == teacher.Email.ToUpper() && u.TeacherId != id))
                ModelState.AddModelError("Email", "This email is already used by a sign-in account.");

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

                var linkedUser = await _userManager.Users.SingleOrDefaultAsync(u => u.TeacherId == id, cancellationToken);
                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                if (linkedUser is not null && !string.Equals(linkedUser.Email, teacher.Email, StringComparison.OrdinalIgnoreCase))
                {
                    var userNameResult = await _userManager.SetUserNameAsync(linkedUser, teacher.Email);
                    var emailResult = userNameResult.Succeeded
                        ? await _userManager.SetEmailAsync(linkedUser, teacher.Email)
                        : userNameResult;
                    if (!userNameResult.Succeeded || !emailResult.Succeeded)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        foreach (var error in (userNameResult.Succeeded ? emailResult.Errors : userNameResult.Errors))
                            ModelState.AddModelError("Email", error.Description);
                        teacher.ImagePath = existingTeacher.ImagePath;
                        return View(teacher);
                    }
                    var stampResult = await _userManager.UpdateSecurityStampAsync(linkedUser);
                    if (!stampResult.Succeeded)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        ModelState.AddModelError(string.Empty, "The teacher's active session could not be invalidated. No profile changes were saved.");
                        teacher.ImagePath = existingTeacher.ImagePath;
                        return View(teacher);
                    }
                }
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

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

            if (await _context.TeacherAssignments.AnyAsync(x => x.TeacherId == id))
            {
                TempData["Error"] = "This teacher has teaching history. Reassign or retain the profile instead of deleting it.";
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
                EmailConfirmed = false,
                EmailConfirmationRequired = true
            };

            await using var transaction = await _context.Database.BeginTransactionAsync();
            var createResult = await _userManager.CreateAsync(
                user, model.Password);

            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync();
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
                // Account and role creation are atomic; a failed role assignment
                // must not leave an unprivileged linked account behind.
                await transaction.RollbackAsync();

                foreach (var error in roleResult.Errors)
                {
                    ModelState.AddModelError(
                        string.Empty, error.Description);
                }

                return View(model);
            }

            await transaction.CommitAsync();

            var confirmationToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(confirmationToken));
            var confirmationUrl = Url.Action("ConfirmEmail", "Account", new { userId = user.Id, code = encodedToken }, Request.Scheme);
            try
            {
                await _emailSender.SendAsync(user.Email!, "Confirm your school account email",
                    $"<p>Confirm this teacher account email address:</p><p><a href=\"{HtmlEncoder.Default.Encode(confirmationUrl ?? string.Empty)}\">Confirm email</a></p>");
                TempData["Success"] = "Teacher login account created. A confirmation link was sent to the teacher's email.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Teacher account confirmation email delivery failed.");
                TempData["Success"] = "Teacher login account created, but confirmation email delivery is unavailable. Contact the school office.";
            }

            return RedirectToAction(nameof(Index));
        }

    }
}
