using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

// Bulk-creates a run of plain ShortAnswer question slots, matching a standard
// paper's numbering, instead of a teacher building each one by hand.
public class GenerateAnswerSheetViewModel
{
    public int ExamId { get; set; }

    [Range(1, 200)]
    [Display(Name = "Number of questions")]
    public int Count { get; set; } = 10;

    [Range(1, 100)]
    [Display(Name = "Points per question")]
    public int PointsEach { get; set; } = 2;

    [Range(1, 1000)]
    [Display(Name = "Start numbering at")]
    public int StartAt { get; set; } = 1;
}