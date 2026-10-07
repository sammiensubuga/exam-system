using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Identity;

namespace ExamSystem.Web.Models;

public enum AttemptStatus
{
    InProgress,
    Submitted,
    TimedOut,
    ProctorTerminated
}

public class Attempt
{
    public int Id { get; set; }

    public int ExamId { get; set; }
    public Exam? Exam { get; set; }

    // FK to AspNetUsers.
    public string StudentId { get; set; } = string.Empty;
    public IdentityUser? Student { get; set; }

    public DateTime StartedAt { get; set; }

    // Server-computed at start: StartedAt + Exam.DurationMinutes. This is what
    // the timer actually checks against — never trust a client-sent duration.
    public DateTime DeadlineAt { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public AttemptStatus Status { get; set; } = AttemptStatus.InProgress;

    public int TotalScore { get; set; }

    public int SeverityScore { get; set; }

    // Teacher-visible note, e.g. when reversing a proctor auto-submit.
    [MaxLength(1000)]
    public string? ReviewNote { get; set; }

    public ICollection<Answer> Answers { get; set; } = new List<Answer>();

    public ICollection<AttemptMessage> Messages { get; set; } = new List<AttemptMessage>();
    public ICollection<ProctorEvent> ProctorEvents { get; set; } = new List<ProctorEvent>();
}