
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.Services;
using SchoolManagement.ViewModels;

namespace SchoolManagement.Controllers
{
    public class AccountController : Controller
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SchoolDbContext _context;
        private readonly StudentRegistrationService _studentRegistration;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<AccountController> _logger;

        public AccountController(SignInManager<ApplicationUser> signInManager, UserManager<ApplicationUser> userManager, SchoolDbContext context, StudentRegistrationService studentRegistration, IEmailSender emailSender, ILogger<AccountController> logger)
        {
            _signInManager = signInManager;
            _userManager = userManager;
            _context = context;
            _studentRegistration = studentRegistration;
            _emailSender = emailSender;
            _logger = logger;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Register() => View(new StudentRegistrationViewModel());

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("registration")]
        public async Task<IActionResult> Register(StudentRegistrationViewModel model, CancellationToken ct)
        {
            if (!ModelState.IsValid) return View(model);

            var result = await _studentRegistration.RegisterAsync(model, ct);
            if (result.Succeeded)
            {
                TempData["Success"] = "Your student account has been created. You can now sign in.";
                return RedirectToAction(nameof(Login));
            }

            if (result.ValidationErrors is { Count: > 0 })
            {
                foreach (var message in result.ValidationErrors)
                    ModelState.AddModelError(nameof(model.Password), message);
            }
            else
                ModelState.AddModelError(string.Empty, result.Message ?? "Registration could not be completed.");

            model.Password = string.Empty;
            model.ConfirmPassword = string.Empty;
            return View(model);
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(
            LoginViewModel model,
            string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var login = model.Email.Trim();
            var user = await _userManager.FindByEmailAsync(login) ?? await _userManager.FindByNameAsync(login);
            if (user is null)
            {
                user = await _userManager.Users.SingleOrDefaultAsync(u => u.StudentId != null &&
                    _context.Students.Any(s => s.StudentId == u.StudentId && s.AdmissionNumber == login));
            }
            if (user is not null && user.StudentId is int studentId &&
                !await _context.Students.AnyAsync(s => s.StudentId == studentId && s.IsActive)) user = null;
            if (user is not null && user.TeacherId is int teacherId &&
                !await _context.Teachers.AnyAsync(t => t.TeacherId == teacherId && t.IsActive)) user = null;

            var result = user is null ? Microsoft.AspNetCore.Identity.SignInResult.Failed : await _signInManager.PasswordSignInAsync(
                user.UserName!,
                model.Password,
                model.RememberMe,
                lockoutOnFailure: true);

            if (result.Succeeded)
            {
                if (!string.IsNullOrEmpty(returnUrl) &&
                    Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }

                return RedirectToAction("Index", "Dashboard");
            }

            ModelState.AddModelError(string.Empty,
                "Invalid email or password.");

            return View(model);
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction("Login", "Account");
        }
    }
}
