namespace ExamSystem.Web.Models;

// One row in the exam's results list.
public class AttemptSummaryViewModel
{
    public int AttemptId { get; set; }
    public string StudentEmail { get; set; } = string.Empty;
    public string? StudentName { get; set; }
    public string? RegistrationNumber { get; set; }
    public AttemptStatus Status { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public int TotalScore { get; set; }
    public int MaxPossibleScore { get; set; }
    public bool HasUngradedShortAnswers { get; set; }
}

// The full detail page for one attempt: every question, what the student answered,
// and, for short answer questions, whatever score a teacher has given it so far.
public class AttemptDetailViewModel
{
    public int AttemptId { get; set; }
    public int ExamId { get; set; }
    public string ExamTitle { get; set; } = string.Empty;
    public string StudentEmail { get; set; } = string.Empty;
    public string? StudentName { get; set; }
    public string? RegistrationNumber { get; set; }
    public AttemptStatus Status { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public int TotalScore { get; set; }
    public int MaxPossibleScore { get; set; }
    public int SeverityScore { get; set; }
    public string? ReviewNote { get; set; }

    public List<AttemptQuestionDetail> Questions { get; set; } = new();
    public List<ProctorEventDetail> ProctorEvents { get; set; } = new();
}

public class AttemptQuestionDetail
{
    public int QuestionId { get; set; }
    public int Order { get; set; }
    public QuestionType Type { get; set; }
    public string Text { get; set; } = string.Empty;
    public int Points { get; set; }

    // For MultipleChoice/TrueFalse: every option, with which one the student picked
    // and which one was actually correct. Safe here, because only a teacher ever sees this.
    public List<AttemptOptionDetail> Options { get; set; } = new();

    public string? TextAnswer { get; set; } // ShortAnswer only
    public int? PointsAwarded { get; set; }
    public bool IsGraded { get; set; }
}

public class AttemptOptionDetail
{
    public int OptionId { get; set; }
    public string Text { get; set; } = string.Empty;
    public bool IsCorrect { get; set; }
    public bool WasSelected { get; set; }
}

public class ProctorEventDetail
{
    public ProctorEventType Type { get; set; }
    public DateTime OccurredAt { get; set; }
    public int SeverityPoints { get; set; }
    public string? SnapshotId { get; set; } // null when no photo was captured for this event
}