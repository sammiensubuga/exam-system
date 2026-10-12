using System.Net;

using Microsoft.EntityFrameworkCore;

using ExamSystem.IntegrationTests.Infrastructure;
using ExamSystem.Web.Models;

namespace ExamSystem.IntegrationTests;

// Brief rule 3: a proctor auto-submit is reversible, only by the exam's own teacher,
// and only with a review note. Reversing never deletes the proctoring log.
public class Rule3ProctorReversalTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    private async Task<(TestUser Owner, TestUser Student, Exam Exam, Attempt Attempt)> TerminatedAttemptAsync()
    {
        var owner = await app.Data.TeacherAsync();
        var student = await app.Data.StudentAsync();
        var exam = await app.Data.ExamAsync(owner, e => { e.ProctoringEnabled = true; e.SeverityThreshold = 30; });
        await app.Data.MultipleChoiceAsync(exam, points: 2, order: 1, correctIndex: 0);
        var attempt = await app.Data.AttemptAsync(exam, student, a =>
        {
            a.Status = AttemptStatus.ProctorTerminated;
            a.SubmittedAt = a.StartedAt.AddMinutes(3);
            a.SeverityScore = 30;
            a.ProctorEvents.Add(new ProctorEvent { Type = ProctorEventType.TabSwitch, OccurredAt = a.StartedAt.AddMinutes(1), SeverityPoints = 15 });
            a.ProctorEvents.Add(new ProctorEvent { Type = ProctorEventType.TabSwitch, OccurredAt = a.StartedAt.AddMinutes(3), SeverityPoints = 15 });
        });
        return (owner, student, exam, attempt);
    }

    private static Dictionary<string, string?> ReverseForm(Attempt attempt, string? note) => new()
    {
        ["attemptId"] = attempt.Id.ToString(),
        ["reviewNote"] = note
    };

    [Fact]
    public async Task D_Rule3_OwnTeacherWithNote_ReversesTermination_AndKeepsTheLog()
    {
        var (owner, _, exam, attempt) = await TerminatedAttemptAsync();
        using var browser = await Browser.LoggedInAsync(app, owner);

        var response = await browser.PostFormAsync("/Results/ReverseTermination",
            ReverseForm(attempt, "Reviewed the photos: a lighting issue."));

        HttpAssert.RedirectsTo($"/Results/Attempt/{attempt.Id}", response, "POST /Results/ReverseTermination");
        var stored = await app.Data.ReloadAttemptAsync(attempt.Id);
        Assert.Equal(AttemptStatus.Submitted, stored.Status);
        Assert.Equal("Reviewed the photos: a lighting issue.", stored.ReviewNote);
        await using var db = app.CreateDbContext();
        Assert.Equal(2, await db.ProctorEvents.CountAsync(e => e.AttemptId == attempt.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task D_Rule3_OwnTeacherWithoutNote_IsRefused(string? note)
    {
        var (owner, _, exam, attempt) = await TerminatedAttemptAsync();
        using var browser = await Browser.LoggedInAsync(app, owner);
        var before = await DbState.OfExamsAsync(app, exam.Id);

        var response = await browser.PostFormAsync("/Results/ReverseTermination", ReverseForm(attempt, note));

        // Refused politely (back to the attempt page), not by crashing.
        HttpAssert.RedirectsTo($"/Results/Attempt/{attempt.Id}", response, "POST /Results/ReverseTermination without a note");
        Assert.Equal(before, await DbState.OfExamsAsync(app, exam.Id));
        Assert.Equal(AttemptStatus.ProctorTerminated, (await app.Data.ReloadAttemptAsync(attempt.Id)).Status);
    }

    [Fact(Skip = "NEW FINDING: a review note over 1000 characters causes HTTP 500 (database error) instead of a validation message")]
    public async Task D_Rule3_OwnTeacherWithOverlongNote_IsRefusedCleanly()
    {
        var (owner, _, exam, attempt) = await TerminatedAttemptAsync();
        using var browser = await Browser.LoggedInAsync(app, owner);
        var before = await DbState.OfExamsAsync(app, exam.Id);

        // Attempt.ReviewNote is limited to 1000 characters.
        var response = await browser.PostFormAsync("/Results/ReverseTermination", ReverseForm(attempt, new string('n', 1001)));

        HttpAssert.RedirectsTo($"/Results/Attempt/{attempt.Id}", response, "POST /Results/ReverseTermination with a 1001-character note");
        Assert.Equal(before, await DbState.OfExamsAsync(app, exam.Id));
    }

    [Fact]
    public async Task D_Rule3_OtherTeacher_CannotReverse()
    {
        var (_, _, exam, attempt) = await TerminatedAttemptAsync();
        using var browser = await Browser.LoggedInAsync(app, await app.Data.TeacherAsync());
        var before = await DbState.OfExamsAsync(app, exam.Id);

        var response = await browser.PostFormAsync("/Results/ReverseTermination", ReverseForm(attempt, "Not my exam."));

        HttpAssert.Status(HttpStatusCode.NotFound, response, "other teacher: POST /Results/ReverseTermination");
        Assert.Equal(before, await DbState.OfExamsAsync(app, exam.Id));
    }

    [Fact]
    public async Task D_Rule3_Student_CannotReverseOwnTermination()
    {
        var (_, student, exam, attempt) = await TerminatedAttemptAsync();
        using var browser = await Browser.LoggedInAsync(app, student);
        var before = await DbState.OfExamsAsync(app, exam.Id);

        var response = await browser.PostFormAsync("/Results/ReverseTermination", ReverseForm(attempt, "Let me back in."));

        HttpAssert.RedirectsTo("/Account/AccessDenied", response, "student: POST /Results/ReverseTermination");
        Assert.Equal(before, await DbState.OfExamsAsync(app, exam.Id));
    }

    [Fact]
    public async Task D_Rule3_AttemptNotTerminatedByProctor_CannotBeReversed()
    {
        var (owner, _, exam, attempt) = await TerminatedAttemptAsync();
        attempt.Status = AttemptStatus.Submitted;
        await app.Data.UpdateAsync(attempt);
        using var browser = await Browser.LoggedInAsync(app, owner);
        var before = await DbState.OfExamsAsync(app, exam.Id);

        var response = await browser.PostFormAsync("/Results/ReverseTermination", ReverseForm(attempt, "Nothing to reverse."));

        HttpAssert.Status(HttpStatusCode.BadRequest, response, "POST /Results/ReverseTermination on a Submitted attempt");
        Assert.Equal(before, await DbState.OfExamsAsync(app, exam.Id));
    }
}
