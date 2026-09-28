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
}