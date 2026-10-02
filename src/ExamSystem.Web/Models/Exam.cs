using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Identity;

namespace ExamSystem.Web.Models;

public class Exam
{
    public int Id { get; set; }

    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string? Description { get; set; }

    // FK to AspNetUsers (IdentityUser uses string keys).
    // Set server-side from the logged-in teacher, never from a form field.
    public string TeacherId { get; set; } = string.Empty;
    public IdentityUser? Teacher { get; set; }

    // Students type this to find the exam. Uniqueness is enforced in the DbContext.
    [MaxLength(20)]
    public string AccessCode { get; set; } = string.Empty;

    [Range(1, 600)]
    public int DurationMinutes { get; set; }

    // Always stored as UTC.
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }

    public bool IsPublished { get; set; }
    public bool ProctoringEnabled { get; set; }

    // Total proctor severity points before auto-submit kicks in.
    public int SeverityThreshold { get; set; } = 100;

    // Correct answers and scores stay hidden from students until this is true.
    public bool ResultsReleased { get; set; }

    // Optional question paper (PDF). The file lives on disk outside wwwroot,
    // so it can't be fetched by URL. Only the relative path and the original
    // file name are stored here.
    [MaxLength(300)]
    public string? PaperPath { get; set; }

    [MaxLength(200)]
    public string? PaperFileName { get; set; }

    // When false (the default), the exam behaves exactly as it always has: anyone
    // with the access code can enter. When true, only emails on this exam's
    // ExamEnrollments list are allowed to start an attempt, even with the right code.
    public bool EnrollmentRestricted { get; set; }

    public ICollection<ExamEnrollment> Enrollments { get; set; } = new List<ExamEnrollment>();

    public ICollection<Question> Questions { get; set; } = new List<Question>();
    public ICollection<Attempt> Attempts { get; set; } = new List<Attempt>();
}
