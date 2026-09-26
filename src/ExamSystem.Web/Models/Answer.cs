using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

public class Answer
{
    public int Id { get; set; }

    public int AttemptId { get; set; }
    public Attempt? Attempt { get; set; }

    public int QuestionId { get; set; }
    public Question? Question { get; set; }

    // Set for MultipleChoice / TrueFalse questions.
    public int? SelectedOptionId { get; set; }
    public Option? SelectedOption { get; set; }

    // Set for ShortAnswer questions.
    [MaxLength(4000)]
    public string? TextAnswer { get; set; }

    public int? PointsAwarded { get; set; }

    // MultipleChoice/TrueFalse are graded automatically on save; ShortAnswer
    // stays false until a teacher grades it manually (or we add nuance later).
    public bool IsGraded { get; set; }

    public DateTime SavedAt { get; set; }
}