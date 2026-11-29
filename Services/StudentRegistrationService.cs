using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using SchoolManagement.Data;
using SchoolManagement.Models;
using SchoolManagement.ViewModels;

namespace SchoolManagement.Services;

public sealed record RegistrationCodeIssue(string? Code, DateTimeOffset? ExpiresAt, string? Error)
{
    public bool Succeeded => Code is not null;
}

public sealed record StudentRegistrationResult(bool Succeeded, string? Message = null, IReadOnlyList<string>? ValidationErrors = null);

/// <summary>
/// Self-service registration is restricted to an existing active student roster row.
/// An administrator issues an expiring signed code; the code is never stored or logged.
/// </summary>
public sealed class StudentRegistrationService(
    SchoolDbContext db,
    UserManager<ApplicationUser> userManager,
    IConfiguration configuration)
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromHours(24);
    private const string RegistrationUnavailable = "Student registration is not configured. Please contact the school office.";
    private const string InvalidRegistration = "Registration could not be completed. Check the details and code, or contact the school office.";

    public async Task<RegistrationCodeIssue> IssueCodeAsync(int studentId, CancellationToken ct = default)
    {
        if (!TryGetSigningKey(out var key))
            return new RegistrationCodeIssue(null, null, RegistrationUnavailable);
        try
        {
            var student = await db.Students.AsNoTracking().SingleOrDefaultAsync(x => x.StudentId == studentId && x.IsActive, ct);
            if (student is null)
                return new RegistrationCodeIssue(null, null, "Only an active student without an account can receive a registration code.");

            if (await userManager.Users.AnyAsync(x => x.StudentId == studentId, ct))
                return new RegistrationCodeIssue(null, null, "This student already has a sign-in account.");

            var expiresAt = DateTimeOffset.UtcNow.Add(CodeLifetime);
            var payload = JsonSerializer.SerializeToUtf8Bytes(new RegistrationCodePayload(studentId, expiresAt.ToUnixTimeSeconds(), Convert.ToHexString(RandomNumberGenerator.GetBytes(16))));
            var payloadPart = WebEncoders.Base64UrlEncode(payload);
            var signature = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payloadPart));
            var code = $"{payloadPart}.{WebEncoders.Base64UrlEncode(signature)}";
            return new RegistrationCodeIssue(code, expiresAt, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task<StudentRegistrationResult> RegisterAsync(StudentRegistrationViewModel input, CancellationToken ct = default)
    {
        if (!TryGetSigningKey(out var key))
            return new StudentRegistrationResult(false, RegistrationUnavailable);

        try
        {
            if (!TryReadPayload(input.RegistrationCode, key, out var payload) ||
                payload.ExpiresAtUnix < DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
                payload.ExpiresAtUnix > DateTimeOffset.UtcNow.Add(CodeLifetime + TimeSpan.FromMinutes(5)).ToUnixTimeSeconds())
                return new StudentRegistrationResult(false, InvalidRegistration);

            var student = await db.Students.SingleOrDefaultAsync(x => x.StudentId == payload.StudentId && x.IsActive, ct);
            if (student is null ||
                !string.Equals(student.AdmissionNumber.Trim(), input.AdmissionNumber.Trim(), StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(student.StudentName.Trim(), input.StudentName.Trim(), StringComparison.OrdinalIgnoreCase) ||
                await userManager.Users.AnyAsync(x => x.StudentId == student.StudentId, ct))
                return new StudentRegistrationResult(false, InvalidRegistration);

            // Serialize duplicate checks with Identity insertion to avoid a race
            // that could create two accounts for one admission/email pair.
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if (await userManager.Users.AnyAsync(x => x.StudentId == student.StudentId, ct))
                return new StudentRegistrationResult(false, InvalidRegistration);

            var email = input.Email.Trim();
            var bootstrapEmail = configuration["BootstrapAdmin:Email"]?.Trim();
            if (!string.IsNullOrWhiteSpace(bootstrapEmail) && string.Equals(email, bootstrapEmail, StringComparison.OrdinalIgnoreCase))
                return new StudentRegistrationResult(false, InvalidRegistration);

            var username = $"student-{student.StudentId}";
            if (await userManager.FindByEmailAsync(email) is not null || await userManager.FindByNameAsync(username) is not null)
                return new StudentRegistrationResult(false, InvalidRegistration);

            var user = new ApplicationUser
            {
                UserName = username,
                Email = email,
                StudentId = student.StudentId,
                EmailConfirmed = false,
                EmailConfirmationRequired = true
            };

            var create = await userManager.CreateAsync(user, input.Password);
            if (!create.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                var messages = create.Errors
                    .Where(x => x.Code is "PasswordTooShort" or "PasswordRequiresNonAlphanumeric" or "PasswordRequiresDigit" or "PasswordRequiresUpper" or "PasswordRequiresLower")
                    .Select(x => x.Description)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                return messages.Length > 0
                    ? new StudentRegistrationResult(false, ValidationErrors: messages)
                    : new StudentRegistrationResult(false, InvalidRegistration);
            }

            var role = await userManager.AddToRoleAsync(user, "Student");
            if (!role.Succeeded)
            {
                await transaction.RollbackAsync(ct);
                return new StudentRegistrationResult(false, "Student registration is temporarily unavailable. Please contact the school office.");
            }

            await transaction.CommitAsync(ct);
            return new StudentRegistrationResult(true);
        }
        catch (DbUpdateException)
        {
            return new StudentRegistrationResult(false, InvalidRegistration);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private bool TryGetSigningKey(out byte[] key)
    {
        var configured = configuration["StudentRegistration:SigningKey"];
        key = Encoding.UTF8.GetBytes(configured ?? string.Empty);
        if (key.Length >= 32) return true;
        CryptographicOperations.ZeroMemory(key);
        key = [];
        return false;
    }

    private static bool TryReadPayload(string? code, byte[] key, out RegistrationCodePayload payload)
    {
        payload = default!;
        if (string.IsNullOrWhiteSpace(code) || code.Length > 2048) return false;
        var parts = code.Trim().Split('.', 2);
        if (parts.Length != 2) return false;
        try
        {
            var suppliedSignature = WebEncoders.Base64UrlDecode(parts[1]);
            var expectedSignature = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(parts[0]));
            if (suppliedSignature.Length != expectedSignature.Length || !CryptographicOperations.FixedTimeEquals(suppliedSignature, expectedSignature))
                return false;

            var json = WebEncoders.Base64UrlDecode(parts[0]);
            payload = JsonSerializer.Deserialize<RegistrationCodePayload>(json)!;
            return payload is not null && payload.StudentId > 0 && payload.ExpiresAtUnix > 0 && !string.IsNullOrWhiteSpace(payload.Nonce);
        }
        catch (FormatException) { return false; }
        catch (JsonException) { return false; }
    }

    private sealed record RegistrationCodePayload(int StudentId, long ExpiresAtUnix, string Nonce);
}
