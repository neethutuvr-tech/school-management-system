
using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.ViewModels
{
    public class CreateTeacherLoginViewModel
    {
        public int TeacherId { get; set; }

        public string TeacherName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        [StringLength(100, MinimumLength = 12)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        [Compare("Password", ErrorMessage = "Passwords do not match.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
