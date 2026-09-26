using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

public class Option
{
    public int Id { get; set; }

    public int QuestionId { get; set; }
    public Question? Question { get; set; }

    [MaxLength(1000)]
    public string Text { get; set; } = string.Empty;

    // Never serialize this to a student-facing view or API response before results are released.
    public bool IsCorrect { get; set; }

    // Display order within the question.
    public int Order { get; set; }
}