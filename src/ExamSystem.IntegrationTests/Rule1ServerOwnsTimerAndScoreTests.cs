using System.Net;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using ExamSystem.IntegrationTests.Infrastructure;
using ExamSystem.Web.Models;
using ExamSystem.Web.Services;

namespace ExamSystem.IntegrationTests;

// Brief rule 1: the server is the source of truth for the exam timer, the score and auto-submit.
// The app reads DateTime.UtcNow directly, so deadlines are tested by storing attempts whose
// deadline is already in the past, never by changing the clock.
public class Rule1ServerOwnsTimerAndScoreTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    private async Task<(Browser Browser, Exam Exam, Question Mcq)> StudentWithExamAsync(Action<Exam>? configure = null)
    {
        var teacher = await app.Data.TeacherAsync();
        var student = await app.Data.StudentAsync();
        var exam = await app.Data.ExamAsync(teacher, configure);
        var mcq = await app.Data.MultipleChoiceAsync(exam, points: 3, order: 1, correctIndex: 1);
        return (await Browser.LoggedInAsync(app, student), exam, mcq);
    }

    private static Dictionary<string, string?> SaveForm(Attempt attempt, Question question, int optionIndex) => new()
    {
        ["attemptId"] = attempt.Id.ToString(),
        ["questionId"] = question.Id.ToString(),
        ["selectedOptionId"] = question.Options.OrderBy(o => o.Order).ElementAt(optionIndex).Id.ToString()
    };

    [Fact]
    public async Task B1_Rule1_DeadlinePassed_ServerClosesAttemptOnNextRequest()
    {
        var (browser, exam, mcq) = await StudentWithExamAsync();
        using var disposeBrowser = browser;
        var deadline = DateTime.UtcNow.AddMinutes(-1);
        var attempt = await app.Data.AttemptAsync(exam, browser.User!, a =>
        {
            a.StartedAt = deadline.AddMinutes(-exam.DurationMinutes);
            a.DeadlineAt = deadline;
            // Saved in time, and correct: it must still count once the server closes the attempt.
            a.Answers.Add(new Answer { QuestionId = mcq.Id, SelectedOptionId = mcq.Options.Single(o => o.IsCorrect).Id, SavedAt = deadline.AddMinutes(-5) });
        });

        var response = await browser.GetAsync($"/Attempts/Take/{attempt.Id}");

        HttpAssert.Status(HttpStatusCode.OK, response, "GET /Attempts/Take on an overdue attempt");
        Assert.Contains("TimedOut", await response.Content.ReadAsStringAsync());
        var stored = await app.Data.ReloadAttemptAsync(attempt.Id);
        Assert.Equal(AttemptStatus.TimedOut, stored.Status);
        Assert.Equal(attempt.DeadlineAt, stored.SubmittedAt); // closed AT the deadline, not when noticed
        Assert.Equal(3, stored.TotalScore);
    }

    [Fact]
    public async Task B2_Rule1_SaveInsideFiveSecondGrace_IsAccepted()
    {
        var (browser, exam, mcq) = await StudentWithExamAsync();
        using var disposeBrowser = browser;
        // One second past the deadline: inside AttemptClock.SaveGrace (5 s).
        var attempt = await app.Data.AttemptAsync(exam, browser.User!, a => a.DeadlineAt = DateTime.UtcNow.AddSeconds(-1));

        var response = await browser.PostFormAsync("/Attempts/Save", SaveForm(attempt, mcq, 1));

        HttpAssert.Status(HttpStatusCode.OK, response, "POST /Attempts/Save 1 s after the deadline");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("saved").GetBoolean());
        Assert.Equal(0, json.RootElement.GetProperty("secondsLeft").GetInt32());
        var stored = await app.Data.ReloadAttemptAsync(attempt.Id);
        Assert.Single(stored.Answers);
    }

    [Fact]
    public async Task B2_Rule1_SaveAfterGrace_IsRejected_AndAttemptIsClosed()
    {
        var (browser, exam, mcq) = await StudentWithExamAsync();
        using var disposeBrowser = browser;
        // Ten seconds past the deadline: outside the 5 s grace.
        var attempt = await app.Data.AttemptAsync(exam, browser.User!, a => a.DeadlineAt = DateTime.UtcNow.AddSeconds(-10));

        var response = await browser.PostFormAsync("/Attempts/Save", SaveForm(attempt, mcq, 1));

        HttpAssert.Status(HttpStatusCode.Conflict, response, "POST /Attempts/Save 10 s after the deadline");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.GetProperty("saved").GetBoolean());
        var stored = await app.Data.ReloadAttemptAsync(attempt.Id);
        Assert.Equal(AttemptStatus.TimedOut, stored.Status);
        // Closing grades the blank question as a real zero; the late answer itself was not stored.
        Assert.All(stored.Answers, a => Assert.Null(a.SelectedOptionId));
        Assert.Equal(0, stored.TotalScore);
    }

    [Fact]
    public async Task B3_Rule1_Submit_ScoreIsComputedOnServer_AndMatchesGradingService()
    {
        var (browser, exam, mcqRight) = await StudentWithExamAsync();
        using var disposeBrowser = browser;
        var tfRight = await app.Data.TrueFalseAsync(exam, points: 2, order: 2, answerIsTrue: false);
        var mcqWrong = await app.Data.MultipleChoiceAsync(exam, points: 5, order: 3, correctIndex: 3);
        var shortAnswer = await app.Data.ShortAnswerAsync(exam, points: 4, order: 4);
        var unanswered = await app.Data.MultipleChoiceAsync(exam, points: 7, order: 5, correctIndex: 0);
        var attempt = await app.Data.AttemptAsync(exam, browser.User!);

        // Through the real Save endpoint, as take-exam.js would.
        HttpAssert.Status(HttpStatusCode.OK, await browser.PostFormAsync("/Attempts/Save", SaveForm(attempt, mcqRight, 1)));
        HttpAssert.Status(HttpStatusCode.OK, await browser.PostFormAsync("/Attempts/Save", SaveForm(attempt, tfRight, 1)));
        HttpAssert.Status(HttpStatusCode.OK, await browser.PostFormAsync("/Attempts/Save", SaveForm(attempt, mcqWrong, 0)));
        HttpAssert.Status(HttpStatusCode.OK, await browser.PostFormAsync("/Attempts/Save", new Dictionary<string, string?>
        {
            ["attemptId"] = attempt.Id.ToString(),
            ["questionId"] = shortAnswer.Id.ToString(),
            ["textAnswer"] = "A typed answer"
        }));

        var submit = await browser.PostFormAsync("/Attempts/Submit", new Dictionary<string, string?> { ["attemptId"] = attempt.Id.ToString() });
        HttpAssert.RedirectsTo($"/Attempts/Take/{attempt.Id}", submit, "POST /Attempts/Submit");

        var stored = await app.Data.ReloadAttemptAsync(attempt.Id);
        Assert.Equal(AttemptStatus.Submitted, stored.Status);

        // Independently grade the same stored answers with the pure GradingService.
        await using var db = app.CreateDbContext();
        var questions = await db.Questions.AsNoTracking().Include(q => q.Options).Where(q => q.ExamId == exam.Id).ToListAsync();
        var expected = GradingService.Grade(
            questions.Select(q => new GradableQuestion(q.Id, q.Type, q.Points, q.Options.FirstOrDefault(o => o.IsCorrect)?.Id)).ToList(),
            stored.Answers.Select(a => new SubmittedAnswer(a.QuestionId, a.SelectedOptionId, a.TextAnswer)).ToList());

        Assert.Equal(GradingService.TotalScore(expected), stored.TotalScore);
        Assert.Equal(3 + 2, stored.TotalScore); // MCQ right (3) + True/False right (2); wrong, blank and short answer give 0
        foreach (var g in expected)
        {
            var answer = stored.Answers.Single(a => a.QuestionId == g.QuestionId);
            Assert.Equal(g.PointsAwarded, answer.PointsAwarded);
            Assert.Equal(g.IsGraded, answer.IsGraded);
        }
        Assert.False(stored.Answers.Single(a => a.QuestionId == shortAnswer.Id).IsGraded); // left for the teacher
        Assert.Equal(0, stored.Answers.Single(a => a.QuestionId == unanswered.Id).PointsAwarded);
    }

    [Fact]
    public async Task B3_Rule1_SubmitAfterDeadline_IsRecordedAsTimedOut_NotSubmitted()
    {
        var (browser, exam, _) = await StudentWithExamAsync();
        using var disposeBrowser = browser;
        // Past the deadline but inside the save grace, so nothing has closed it yet.
        var attempt = await app.Data.AttemptAsync(exam, browser.User!, a => a.DeadlineAt = DateTime.UtcNow.AddSeconds(-2));

        await browser.PostFormAsync("/Attempts/Submit", new Dictionary<string, string?> { ["attemptId"] = attempt.Id.ToString() });

        Assert.Equal(AttemptStatus.TimedOut, (await app.Data.ReloadAttemptAsync(attempt.Id)).Status);
    }

    [Fact]
    public async Task B4_Rule1_ProctorAutoSubmit_IsDecidedByServer_WhenSeverityReachesThreshold()
    {
        // TabSwitch is worth 15 points; a threshold of 30 is reached on the second event.
        var (browser, exam, _) = await StudentWithExamAsync(e => { e.ProctoringEnabled = true; e.SeverityThreshold = 30; });
        using var disposeBrowser = browser;
        var attempt = await app.Data.AttemptAsync(exam, browser.User!);
        var form = new Dictionary<string, string> { ["attemptId"] = attempt.Id.ToString(), ["type"] = nameof(ProctorEventType.TabSwitch) };

        using var first = JsonDocument.Parse(await (await browser.PostMultipartAsync("/Attempts/ProctorEvent", form)).Content.ReadAsStringAsync());
        Assert.False(first.RootElement.GetProperty("terminated").GetBoolean());
        Assert.Equal(AttemptStatus.InProgress, (await app.Data.ReloadAttemptAsync(attempt.Id)).Status);

        using var second = JsonDocument.Parse(await (await browser.PostMultipartAsync("/Attempts/ProctorEvent", form)).Content.ReadAsStringAsync());
        Assert.True(second.RootElement.GetProperty("terminated").GetBoolean());

        var stored = await app.Data.ReloadAttemptAsync(attempt.Id);
        Assert.Equal(AttemptStatus.ProctorTerminated, stored.Status);
        Assert.Equal(30, stored.SeverityScore);
        Assert.NotNull(stored.SubmittedAt);
    }
}
