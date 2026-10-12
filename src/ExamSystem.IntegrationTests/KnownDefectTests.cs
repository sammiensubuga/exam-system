using System.Net;

using Microsoft.EntityFrameworkCore;

using ExamSystem.IntegrationTests.Infrastructure;
using ExamSystem.Web.Models;

namespace ExamSystem.IntegrationTests;

// F: known defects, written as tests of the CORRECT behaviour and skipped until the task
// that fixes each one. Remove the Skip in that task; the test must then pass.
public class KnownDefectTests(ExamAppFactory app) : IClassFixture<ExamAppFactory>
{
    [Fact(Skip = "Known defect F2 — enable in T02")]
    public async Task F2_RegisterAsTeacher_IsRejected()
    {
        var email = $"self-teacher-{Guid.NewGuid():N}@test.invalid";
        var password = $"Aa1!{Guid.NewGuid():N}";
        using var browser = new Browser(app);
        var page = await browser.GetStringAsync("/Account/Register");

        await browser.PostFormWithoutTokenAsync("/Account/Register", new Dictionary<string, string?>
        {
            ["__RequestVerificationToken"] = Browser.ExtractToken(page),
            ["FullName"] = "Self-made Teacher",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
            ["Role"] = "Teacher"
        });

        await using var db = app.CreateDbContext();
        var becameTeacher = await (
            from u in db.Users
            join ur in db.UserRoles on u.Id equals ur.UserId
            join r in db.Roles on ur.RoleId equals r.Id
            where u.Email == email && r.Name == "Teacher"
            select u).AnyAsync();
        Assert.False(becameTeacher, "Anyone can register themselves as a Teacher.");
    }

    [Fact(Skip = "Known defect F3 — enable in T02")]
    public async Task F3_AccountLocksAfterRepeatedFailedLogins()
    {
        var student = await app.Data.StudentAsync();
        using var browser = new Browser(app);

        for (var i = 0; i < 10; i++)
        {
            await browser.SubmitLoginFormAsync(student.Email, student.Password + "wrong");
        }

        // Even the right password must now be refused while the account is locked out.
        var response = await browser.SubmitLoginFormAsync(student.Email, student.Password);
        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact(Skip = "Known defect F7 — enable in T05")]
    public async Task F7_IdentityScaffoldRegisterPage_Returns404()
    {
        using var browser = new Browser(app);

        HttpAssert.Status(HttpStatusCode.NotFound, await browser.GetAsync("/Identity/Account/Register"),
            "GET /Identity/Account/Register (bypasses the app's own Register rules)");
    }

    [Fact(Skip = "Known defect F8 — enable in T06")]
    public async Task F8_ProctorEventWithUnknownType_Returns400()
    {
        var teacher = await app.Data.TeacherAsync();
        var student = await app.Data.StudentAsync();
        var exam = await app.Data.ExamAsync(teacher, e => e.ProctoringEnabled = true);
        var attempt = await app.Data.AttemptAsync(exam, student);
        using var browser = await Browser.LoggedInAsync(app, student);

        foreach (var type in new[] { "999", "NotARealEventType" })
        {
            var response = await browser.PostMultipartAsync("/Attempts/ProctorEvent", new Dictionary<string, string>
            {
                ["attemptId"] = attempt.Id.ToString(),
                ["type"] = type
            });

            HttpAssert.Status(HttpStatusCode.BadRequest, response, $"POST /Attempts/ProctorEvent type={type}");
        }

        await using var db = app.CreateDbContext();
        Assert.Equal(0, await db.ProctorEvents.CountAsync(e => e.AttemptId == attempt.Id));
    }

    [Fact(Skip = "Known defect F6 — enable in T04")]
    public async Task F6_StartWithoutRecordedConsent_IsRejected()
    {
        var teacher = await app.Data.TeacherAsync();
        var student = await app.Data.StudentAsync();
        var exam = await app.Data.ExamAsync(teacher, e => e.ProctoringEnabled = true);
        await app.Data.MultipleChoiceAsync(exam, points: 1, order: 1, correctIndex: 0);
        using var browser = await Browser.LoggedInAsync(app, student);

        // Straight to Start, never having agreed on the Consent page.
        await browser.PostFormAsync("/Attempts/Start", new Dictionary<string, string?> { ["code"] = exam.AccessCode });

        await using var db = app.CreateDbContext();
        Assert.False(await db.Attempts.AnyAsync(a => a.ExamId == exam.Id && a.StudentId == student.Id),
            "A proctored attempt started without any recorded consent.");
    }
}
