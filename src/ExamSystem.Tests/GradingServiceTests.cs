using ExamSystem.Web.Models;
using ExamSystem.Web.Services;
using Xunit;

namespace ExamSystem.Tests;

public class GradingServiceTests
{
    [Fact]
    public void CorrectMultipleChoiceAnswer_AwardsFullPoints()
    {
        var questions = new[]
        {
            new GradableQuestion(QuestionId: 1, Type: QuestionType.MultipleChoice, Points: 2, CorrectOptionId: 10)
        };
        var answers = new[]
        {
            new SubmittedAnswer(QuestionId: 1, SelectedOptionId: 10, TextAnswer: null)
        };

        var result = GradingService.Grade(questions, answers);

        var graded = Assert.Single(result);
        Assert.Equal(2, graded.PointsAwarded);
        Assert.True(graded.IsGraded);
    }

    [Fact]
    public void WrongMultipleChoiceAnswer_AwardsZero()
    {
        var questions = new[]
        {
            new GradableQuestion(1, QuestionType.MultipleChoice, Points: 2, CorrectOptionId: 10)
        };
        var answers = new[]
        {
            new SubmittedAnswer(1, SelectedOptionId: 11, TextAnswer: null) // a different, wrong option
        };

        var result = GradingService.Grade(questions, answers);

        var graded = Assert.Single(result);
        Assert.Equal(0, graded.PointsAwarded);
        Assert.True(graded.IsGraded); // wrong is still a judgment, not "not yet looked at"
    }

    [Fact]
    public void BlankAnswer_IsGradedAsZero_NotLeftUngraded()
    {
        var questions = new[]
        {
            new GradableQuestion(1, QuestionType.MultipleChoice, Points: 5, CorrectOptionId: 10)
        };
        var answers = Array.Empty<SubmittedAnswer>(); // the student never answered this one

        var result = GradingService.Grade(questions, answers);

        var graded = Assert.Single(result);
        Assert.Equal(0, graded.PointsAwarded);
        Assert.True(graded.IsGraded);
    }

    [Fact]
    public void TrueFalseAnswer_GradesTheSameWayAsMultipleChoice()
    {
        // True/False is stored as two Options, same as multiple choice, so it should
        // grade through the exact same path with no special-casing.
        var questions = new[]
        {
            new GradableQuestion(1, QuestionType.TrueFalse, Points: 1, CorrectOptionId: 20) // 20 = "True"
        };
        var answers = new[]
        {
            new SubmittedAnswer(1, SelectedOptionId: 20, TextAnswer: null)
        };

        var result = GradingService.Grade(questions, answers);

        Assert.Equal(1, result[0].PointsAwarded);
    }

    [Fact]
    public void ShortAnswer_IsNeverAutoGraded_RegardlessOfWhatWasTyped()
    {
        var questions = new[]
        {
            new GradableQuestion(1, QuestionType.ShortAnswer, Points: 5, CorrectOptionId: null)
        };
        var answers = new[]
        {
            new SubmittedAnswer(1, SelectedOptionId: null, TextAnswer: "a very good answer, or maybe not")
        };

        var result = GradingService.Grade(questions, answers);

        var graded = Assert.Single(result);
        Assert.Null(graded.PointsAwarded);
        Assert.False(graded.IsGraded); // waits for a teacher, however good the text looks
    }

    [Fact]
    public void TotalScore_OnlyCountsGradedQuestions_NotUngradedShortAnswers()
    {
        var graded = new[]
        {
            new GradedAnswer(QuestionId: 1, PointsAwarded: 2, IsGraded: true),
            new GradedAnswer(QuestionId: 2, PointsAwarded: 0, IsGraded: true),
            new GradedAnswer(QuestionId: 3, PointsAwarded: null, IsGraded: false) // an ungraded short answer
        };

        var total = GradingService.TotalScore(graded);

        // 2 + 0 = 2. The ungraded question contributes nothing yet, not even as a zero.
        Assert.Equal(2, total);
    }

    [Fact]
    public void MixedExam_GradesEachQuestionIndependently()
    {
        var questions = new[]
        {
            new GradableQuestion(1, QuestionType.MultipleChoice, Points: 2, CorrectOptionId: 10),
            new GradableQuestion(2, QuestionType.TrueFalse, Points: 1, CorrectOptionId: 20),
            new GradableQuestion(3, QuestionType.ShortAnswer, Points: 5, CorrectOptionId: null)
        };
        var answers = new[]
        {
            new SubmittedAnswer(1, SelectedOptionId: 10, TextAnswer: null), // correct
            new SubmittedAnswer(2, SelectedOptionId: 21, TextAnswer: null), // wrong (21 != 20)
            new SubmittedAnswer(3, SelectedOptionId: null, TextAnswer: "an essay")
        };

        var result = GradingService.Grade(questions, answers);

        Assert.Equal(2, result[0].PointsAwarded); // Q1 correct: full points
        Assert.Equal(0, result[1].PointsAwarded);  // Q2 wrong: zero
        Assert.Null(result[2].PointsAwarded);      // Q3 short answer: untouched
        Assert.False(result[2].IsGraded);

        Assert.Equal(2, GradingService.TotalScore(result)); // only Q1's 2 points count so far
    }
}