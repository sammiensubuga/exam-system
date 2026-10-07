namespace ExamSystem.Web.Models;

public class StudentDashboardViewModel
{
    public string StudentName { get; set; } = string.Empty;
    public int AttemptsCount { get; set; }
    public int CompletedCount { get; set; }
    public List<StudentAttemptRow> RecentAttempts { get; set; } = new();
    public List<UpcomingExamRow> UpcomingExams { get; set; } = new();
}

public class StudentAttemptRow
{
    public int AttemptId { get; set; }
    public string ExamTitle { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime? SubmittedAt { get; set; }
    public int? Score { get; set; } // null until the teacher releases results
    public int MaxScore { get; set; }
}

public class UpcomingExamRow
{
    public string ExamTitle { get; set; } = string.Empty;
    public string AccessCode { get; set; } = string.Empty;
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
}