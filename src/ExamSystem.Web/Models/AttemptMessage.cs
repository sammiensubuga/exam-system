using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

// One row per chat message exchanged during an attempt, either direction.
// Polled by both sides the same way the live-monitoring grid is polled —
// no persistent connection, just "what's new since I last checked."
public class AttemptMessage
{
    public int Id { get; set; }

    public int AttemptId { get; set; }
    public Attempt? Attempt { get; set; }

    public bool FromTeacher { get; set; }

    [MaxLength(1000)]
    public string Text { get; set; } = string.Empty;

    public DateTime SentAt { get; set; }

    // True once the recipient's side has actually seen it, so an unread badge
    // can be shown without needing to compare timestamps against "last checked."
    public bool Read { get; set; }
}