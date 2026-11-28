using System.ComponentModel.DataAnnotations;

namespace SchoolManagement.Models;

public sealed class AiQuestionInput
{
    [Required, StringLength(2000, MinimumLength = 3)]
    public string Question { get; set; } = string.Empty;
}
