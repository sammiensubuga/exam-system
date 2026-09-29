using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

public class EnterCodeViewModel
{
    [Required(ErrorMessage = "Enter the access code from your teacher.")]
    [MaxLength(20)]
    [Display(Name = "Access code")]
    public string Code { get; set; } = string.Empty;
}

// What a student sees before starting an exam. It deliberately has no questions,
// options or answers, so nothing sensitive can leak from this page.
public class ExamIntroViewModel
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }
    public int QuestionCount { get; set; }
    public int TotalPoints { get; set; }
    public bool HasPaper { get; set; }
    public bool ProctoringEnabled { get; set; }

    // Carried through the "Ready" page so Start can look the exam up again.
    // Start re-checks everything, so tampering with this gains nothing.
    public string Code { get; set; } = string.Empty;
}

// The consent screen shown before a proctored exam's camera turns on.
public class ProctorConsentViewModel
{
    public string ExamTitle { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
}