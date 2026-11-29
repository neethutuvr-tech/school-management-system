using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.ViewModels;

public sealed class ResetPasswordViewModel
{
    [Required] public string UserId { get; set; } = string.Empty;
    [Required] public string Code { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), MinLength(12), StringLength(100)]
    public string Password { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = string.Empty;
}