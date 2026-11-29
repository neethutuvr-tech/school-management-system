
using Microsoft.AspNetCore.Identity;

namespace SchoolManagement.Models
{
    public class ApplicationUser : IdentityUser
    {
        public int? StudentId { get; set; }

        public int? TeacherId { get; set; }

        // False by default preserves sign-in for accounts created before the
        // confirmation policy. New self-service/staff accounts opt in explicitly.
        public bool EmailConfirmationRequired { get; set; }
    }
}
