using System.ComponentModel.DataAnnotations;

using Microsoft.CodeAnalysis.Options;

namespace ExamSystem.Web.Models;

public enum QuestionType
{
    MultipleChoice,
    TrueFalse,
    ShortAnswer
}

public class Question
{
    public int Id { get; set; }

    public int ExamId { get; set; }
    public Exam? Exam { get; set; }

    public QuestionType Type { get; set; }

    [MaxLength(2000)]
    public string Text { get; set; } = string.Empty;

    [Range(0, 1000)]
    public int Points { get; set; }

    // Display order within the exam.
    public int Order { get; set; }

    public ICollection<Option> Options { get; set; } = new List<Option>();
}