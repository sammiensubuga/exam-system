namespace ExamSystem.Web.Models;

public class TeacherDashboardViewModel
{
    public string TeacherName { get; set; } = string.Empty;
    public int ExamCount { get; set; }
    public int PublishedCount { get; set; }
    public int AttemptCount { get; set; }
    public int NeedsGradingCount { get; set; }
    public List<AttentionItem> AttentionItems { get; set; } = new();
    public List<Exam> RecentExams { get; set; } = new();
}

public class AttentionItem
{
    public string ExamTitle { get; set; } = string.Empty;
    public int ExamId { get; set; }
    public string Message { get; set; } = string.Empty;
    public bool IsUrgent { get; set; } // true = proctoring flag (red), false = grading (neutral)
    public int? AttemptId { get; set; } // set for a specific flagged attempt; null for an exam-level grading item
}