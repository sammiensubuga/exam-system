using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

public class ExamViewModel
{
    public int Id { get; set; }

    [Required]
    [MaxLength(200)]
    [Display(Name = "Title")]
    public string Title { get; set; } = string.Empty;

    [MaxLength(2000)]
    [Display(Name = "Description")]
    public string? Description { get; set; }

    [Required]
    [MaxLength(20)]
    [Display(Name = "Access code")]
    public string AccessCode { get; set; } = string.Empty;

    [Required]
    [Range(1, 600)]
    [Display(Name = "Duration (minutes)")]
    public int DurationMinutes { get; set; } = 60;

    [Required]
    [Display(Name = "Starts at")]
    [DataType(DataType.DateTime)]
    public DateTime StartsAt { get; set; } = DateTime.Now;

    [Required]
    [Display(Name = "Ends at")]
    [DataType(DataType.DateTime)]
    public DateTime EndsAt { get; set; } = DateTime.Now.AddHours(1);

    [Display(Name = "Proctoring enabled")]
    public bool ProctoringEnabled { get; set; }

    [Range(0, 1000)]
    [Display(Name = "Severity threshold before auto-submit")]
    public int SeverityThreshold { get; set; } = 100;

    // The uploaded question paper. Validated in the controller (PDF only, size-capped)
    // before anything is written to disk.
    [Display(Name = "Question paper (PDF)")]
    public Microsoft.AspNetCore.Http.IFormFile? Paper { get; set; }

    // Edit page only: tick to remove the existing paper without uploading a new one.
    [Display(Name = "Remove current paper")]
    public bool RemovePaper { get; set; }

    // Shown on the Edit page so the teacher can see what's currently attached.
    // Display-only, and the controller never reads it back from the form.
    public string? PaperFileName { get; set; }
}