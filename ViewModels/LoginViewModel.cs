
using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.ViewModels
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Enter your staff email or student admission number")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please enter your password")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        public bool RememberMe { get; set; }
    }
}
