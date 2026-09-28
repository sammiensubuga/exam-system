using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

public class QuestionViewModel
{
    public int Id { get; set; }

    // Set from the route, never trusted as an ownership claim.
    public int ExamId { get; set; }

    [Display(Name = "Question type")]
    public QuestionType Type { get; set; } = QuestionType.MultipleChoice;

    [Required]
    [MaxLength(2000)]
    [Display(Name = "Question")]
    public string Text { get; set; } = string.Empty;

    [Range(0, 1000)]
    [Display(Name = "Points")]
    public int Points { get; set; } = 1;

    [Range(1, 1000)]
    [Display(Name = "Position in exam")]
    public int Order { get; set; } = 1;

    // Multiple choice: up to four option texts. Blank ones are ignored.
    public List<string?> OptionTexts { get; set; } = new() { "", "", "", "" };

    // Multiple choice: index (0-3) of the correct option.
    public int CorrectIndex { get; set; }

    // True/False: whether the correct answer is "True".
    public bool TrueFalseAnswer { get; set; } = true;
}