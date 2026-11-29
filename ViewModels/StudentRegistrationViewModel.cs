using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.ViewModels;

public sealed class StudentRegistrationViewModel
{
    [Required, StringLength(100)]
    public string StudentName { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string AdmissionNumber { get; set; } = string.Empty;

    [Required, StringLength(2048)]
    public string RegistrationCode { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), MinLength(12), StringLength(100)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = string.Empty;
}
