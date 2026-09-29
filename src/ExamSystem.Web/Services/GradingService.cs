using ExamSystem.Web.Models;

namespace ExamSystem.Web.Services;

// A question as grading needs to see it. Not the EF entity: this type carries no
// database dependency, so a test can construct one directly with no DbContext at all.
public record GradableQuestion(int QuestionId, QuestionType Type, int Points, int? CorrectOptionId);

// What a student actually submitted for one question, or nothing if they left it blank.
public record SubmittedAnswer(int QuestionId, int? SelectedOptionId, string? TextAnswer);

// The result for one question after grading.
public record GradedAnswer(int QuestionId, int? PointsAwarded, bool IsGraded);

public static class GradingService
{
    // MultipleChoice and TrueFalse are graded here, immediately and automatically.
    // ShortAnswer is never graded here: it always comes back IsGraded = false,
    // PointsAwarded = null, because only a teacher can judge free text.
    public static IReadOnlyList<GradedAnswer> Grade(
        IEnumerable<GradableQuestion> questions,
        IEnumerable<SubmittedAnswer> answers)
    {
        var byQuestion = answers.ToDictionary(a => a.QuestionId);
        var results = new List<GradedAnswer>();

        foreach (var question in questions)
        {
            if (question.Type == QuestionType.ShortAnswer)
            {
                results.Add(new GradedAnswer(question.QuestionId, null, false));
                continue;
            }

            byQuestion.TryGetValue(question.QuestionId, out var submitted);

            // Blank, or an option that doesn't match the correct one, both score zero.
            // A blank answer must still be marked IsGraded = true: it was judged, and
            // the judgment was zero, not "not yet looked at".
            var isCorrect = submitted?.SelectedOptionId != null
                             && submitted.SelectedOptionId == question.CorrectOptionId;

            results.Add(new GradedAnswer(question.QuestionId, isCorrect ? question.Points : 0, true));
        }

        return results;
    }

    // The total from only the questions that have been graded. Any ungraded short
    // answer contributes nothing yet; its points arrive once a teacher grades it by hand.
    public static int TotalScore(IEnumerable<GradedAnswer> graded) =>
        graded.Where(g => g.IsGraded).Sum(g => g.PointsAwarded ?? 0);
}