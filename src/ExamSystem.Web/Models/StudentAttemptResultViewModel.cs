namespace ExamSystem.Web.Models;

public class StudentAttemptResultViewModel
{
    public int AttemptId { get; set; }
    public string ExamTitle { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime? SubmittedAt { get; set; }
    public int TotalScore { get; set; }
    public int MaxPossibleScore { get; set; }
    public List<StudentResultQuestion> Questions { get; set; } = new();
}

public class StudentResultQuestion
{
    public int Order { get; set; }
    public QuestionType Type { get; set; }
    public string Text { get; set; } = string.Empty;
    public int Points { get; set; }
    public int? PointsAwarded { get; set; }
    public bool IsGraded { get; set; }
    public string? TextAnswer { get; set; }
    public List<StudentResultOption> Options { get; set; } = new();
}

public class StudentResultOption
{
    public string Text { get; set; } = string.Empty;
    public bool IsCorrect { get; set; }
    public bool WasSelected { get; set; }
}