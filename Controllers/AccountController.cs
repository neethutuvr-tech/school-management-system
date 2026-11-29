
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
                var registeredUser = await _userManager.FindByEmailAsync(model.Email.Trim());
                if (registeredUser is not null)
                {
                    var token = await _userManager.GenerateEmailConfirmationTokenAsync(registeredUser);
                    var encoded = WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token));
                    var callback = Url.Action(nameof(ConfirmEmail), "Account", new { userId = registeredUser.Id, code = encoded }, Request.Scheme);
                    try
                    {
                        await _emailSender.SendAsync(registeredUser.Email!, "Confirm your school account email",
                            $"<p>Confirm your email address by following this link:</p><p><a href=\"{HtmlEncoder.Default.Encode(callback ?? string.Empty)}\">Confirm email</a></p>", ct);
                        TempData["Success"] = "Your student account was created. Check your email for the confirmation link before signing in.";
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Student registration confirmation email delivery failed.");
                        TempData["Success"] = "Your student account was created, but confirmation email delivery is not available. Contact the school office.";
                    }
                }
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

            var result = user is null || (user.EmailConfirmationRequired && !user.EmailConfirmed)
                ? Microsoft.AspNetCore.Identity.SignInResult.Failed
                : await _signInManager.PasswordSignInAsync(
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

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ForgotPassword() => View();

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string? email, CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(email))
            {
                var user = await _userManager.FindByEmailAsync(email.Trim());
                if (user is not null && await _userManager.IsEmailConfirmedAsync(user))
                {
                    var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                    var encoded = WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token));
                    var callback = Url.Action(nameof(ResetPassword), "Account", new { userId = user.Id, code = encoded }, Request.Scheme);
                    try
                    {
                        await _emailSender.SendAsync(user.Email!, "Reset your school account password",
                            $"<p>Use this link to reset your password:</p><p><a href=\"{HtmlEncoder.Default.Encode(callback ?? string.Empty)}\">Reset password</a></p><p>If you did not request this, ignore this message.</p>", ct);
                    }
                    catch (Exception ex) { _logger.LogError(ex, "Password reset email delivery failed."); }
                }
            }
            return View("ForgotPasswordConfirmation");
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ResetPassword(string? code, string? userId)
        {
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(userId)) return BadRequest();
            return View(new ResetPasswordViewModel { Code = code, UserId = userId });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);
            var user = await _userManager.FindByIdAsync(model.UserId);
            if (user is null || !await _userManager.IsEmailConfirmedAsync(user))
                return RedirectToAction(nameof(ResetPasswordConfirmation));
            try
            {
                var token = System.Text.Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(model.Code));
                var result = await _userManager.ResetPasswordAsync(user, token, model.Password);
                if (result.Succeeded) return RedirectToAction(nameof(ResetPasswordConfirmation));
                foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            }
            catch (FormatException) { ModelState.AddModelError(string.Empty, "The password reset link is invalid or expired."); }
            return View(model);
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ResetPasswordConfirmation() => View();

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ConfirmEmail(string? userId, string? code)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code)) return BadRequest();
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null) return NotFound();
            try
            {
                var token = System.Text.Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
                var result = await _userManager.ConfirmEmailAsync(user, token);
                if (result.Succeeded && user.EmailConfirmationRequired)
                {
                    user.EmailConfirmationRequired = false;
                    var update = await _userManager.UpdateAsync(user);
                    if (!update.Succeeded)
                    {
                        _logger.LogError("Email was confirmed but confirmation-policy state could not be updated for user {UserId}.", user.Id);
                        return View("ConfirmEmail", false);
                    }
                }
                return View("ConfirmEmail", result.Succeeded);
            }
            catch (FormatException) { return View("ConfirmEmail", false); }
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
