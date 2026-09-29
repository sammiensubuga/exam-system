namespace ExamSystem.Web.Models;

// What a student's browser receives while taking an exam. No IsCorrect anywhere,
// on any question, at any point. This model is what is sent to the view and, later,
// rendered into the page; it never carries the fact of which option is right.
public class TakeExamViewModel
{
    public int AttemptId { get; set; }
    public string ExamTitle { get; set; } = string.Empty;
    public string? ExamDescription { get; set; }
    public bool HasPaper { get; set; }
    public bool ProctoringEnabled { get; set; }

    public DateTime DeadlineAt { get; set; }
    public int SecondsLeft { get; set; }
    public string Status { get; set; } = string.Empty; // matches AttemptStatus.ToString()

    public List<TakeQuestionViewModel> Questions { get; set; } = new();
}

public class TakeQuestionViewModel
{
    public int QuestionId { get; set; }
    public int Order { get; set; }
    public QuestionType Type { get; set; }
    public string Text { get; set; } = string.Empty;
    public int Points { get; set; }

    public List<TakeOptionViewModel> Options { get; set; } = new();

    // The student's own saved answer, so the page can be reloaded without losing it.
    public int? SelectedOptionId { get; set; }
    public string? TextAnswer { get; set; }
}

public class TakeOptionViewModel
{
    public int OptionId { get; set; }
    public string Text { get; set; } = string.Empty;
    // Deliberately no IsCorrect field here.
}